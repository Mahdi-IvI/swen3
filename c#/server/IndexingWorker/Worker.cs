using System.Text.Json;
using Microsoft.Extensions.Options;
using Models.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace IndexingWorker;

public sealed class Worker(
    IOptions<RabbitMqOptions> options,
    IServiceScopeFactory scopeFactory,
    ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        var factory = new ConnectionFactory
        {
            HostName = settings.HostName,
            Port = settings.Port,
            UserName = settings.UserName,
            Password = settings.Password
        };

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: settings.ResultQueueName, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            OcrResultMessage? message;
            try
            {
                message = JsonSerializer.Deserialize<OcrResultMessage>(
                    delivery.Body.Span, JsonSerializerOptions.Web);
                if (message is null || message.MessageId == Guid.Empty || message.DocumentId <= 0
                    || string.IsNullOrWhiteSpace(message.FileName) || string.IsNullOrWhiteSpace(message.Username)
                    || (message.Succeeded && message.ExtractedText is null))
                {
                    throw new JsonException("Invalid OCR result message.");
                }
            }
            catch (JsonException exception)
            {
                logger.LogWarning(exception, "Rejected invalid OCR result {MessageId}.",
                    delivery.BasicProperties.MessageId);
                await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            if (!message.Succeeded)
            {
                logger.LogWarning("OCR failed for document {DocumentId} ({FileName}): {Error}",
                    message.DocumentId, message.FileName, message.Error);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false,
                    cancellationToken: stoppingToken);
                return;
            }

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var indexingService = scope.ServiceProvider.GetRequiredService<IndexingService>();
                await indexingService.ProcessAsync(message, stoppingToken);
                logger.LogInformation("Saved and indexed {CharacterCount} OCR characters for document {DocumentId}.",
                    message.ExtractedText!.Length, message.DocumentId);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false,
                    cancellationToken: stoppingToken);
            }
            catch (KeyNotFoundException exception)
            {
                logger.LogWarning(exception, "OCR result refers to missing document {DocumentId}.",
                    message.DocumentId);
                await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false,
                    cancellationToken: stoppingToken);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Could not save or index document {DocumentId}; retrying in 5 seconds.",
                    message.DocumentId);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true,
                    cancellationToken: stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(queue: settings.ResultQueueName, autoAck: false,
            consumer: consumer, cancellationToken: stoppingToken);
        logger.LogInformation("Indexing worker is waiting for OCR results on {QueueName}.", settings.ResultQueueName);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
