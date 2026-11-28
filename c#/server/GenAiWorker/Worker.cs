using System.Net;
using System.Text.Json;
using Dal;
using Microsoft.Extensions.Options;
using Models.Messaging;
using Npgsql;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace GenAiWorker;

public class Worker(
    IOptions<RabbitMqOptions> rabbitOptions,
    IOptions<GeminiOptions> geminiOptions,
    IServiceScopeFactory scopeFactory,
    ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(geminiOptions.Value.ApiKey))
        {
            logger.LogWarning("Gemini API key is missing. Summary jobs will stay queued.");
            return;
        }

        var settings = rabbitOptions.Value;
        var factory = new ConnectionFactory
        {
            HostName = settings.HostName,
            Port = settings.Port,
            UserName = settings.UserName,
            Password = settings.Password
        };

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(settings.SummaryQueueName, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            OcrResultMessage? message = null;
            try
            {
                message = JsonSerializer.Deserialize<OcrResultMessage>(delivery.Body.Span, JsonSerializerOptions.Web);
                if (message is null || message.DocumentId <= 0 || string.IsNullOrWhiteSpace(message.Username))
                {
                    throw new JsonException("Invalid summary job.");
                }

                await SummarizeDocumentAsync(message, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                if (!delivery.Redelivered && IsTemporary(exception))
                {
                    logger.LogWarning(exception, "Summary for document {DocumentId} failed; retrying once in 5 seconds.",
                        message?.DocumentId);
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true,
                        cancellationToken: stoppingToken);
                }
                else
                {
                    logger.LogError(exception, "Could not generate or save the summary for document {DocumentId}.",
                        message?.DocumentId);
                    await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false,
                        cancellationToken: stoppingToken);
                }

                return;
            }

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        };

        await channel.BasicConsumeAsync(settings.SummaryQueueName, autoAck: false, consumer: consumer,
            cancellationToken: stoppingToken);
        logger.LogInformation("GenAI worker is waiting for OCR results on {QueueName}.", settings.SummaryQueueName);
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task SummarizeDocumentAsync(OcrResultMessage message, CancellationToken cancellationToken)
    {
        if (!message.Succeeded || string.IsNullOrWhiteSpace(message.ExtractedText))
        {
            logger.LogInformation("Skipping summary for document {DocumentId} without OCR text.", message.DocumentId);
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var documents = scope.ServiceProvider.GetRequiredService<IDocumentRepository>();
        var document = await documents.GetDocumentByIdAsync(message.Username, message.DocumentId);
        if (document is null || document.Summary is not null) return;

        logger.LogInformation("Requesting a Gemini summary for document {DocumentId}.", message.DocumentId);
        var gemini = scope.ServiceProvider.GetRequiredService<GeminiClient>();
        var summary = await gemini.SummarizeAsync(message.ExtractedText, cancellationToken);
        if (await documents.SaveSummaryAsync(message.Username, message.DocumentId, summary, cancellationToken))
        {
            logger.LogInformation("Saved the summary for document {DocumentId}.", message.DocumentId);
        }
    }

    private static bool IsTemporary(Exception exception) => exception switch
    {
        HttpRequestException http => http.StatusCode is null or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
                                     || (int?)http.StatusCode >= 500,
        OperationCanceledException => true,
        NpgsqlException { IsTransient: true } => true,
        _ => false
    };
}
