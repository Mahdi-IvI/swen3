using System.Text.Json;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;
using Models.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using OcrWorker.Storage;

namespace OcrWorker;

public class Worker(
    IOptions<RabbitMqOptions> options,
    IOptions<MinioStorageOptions> minioOptions,
    IMinioClient minioClient,
    ILogger<Worker> logger) : BackgroundService
{
    // Verbindet sich mit RabbitMQ und wartet im Hintergrund auf Aufträge.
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
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true), cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: settings.QueueName, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            queue: settings.ResultQueueName, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(
            queue: settings.SummaryQueueName, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: stoppingToken);
        await channel.ExchangeDeclareAsync(
            exchange: settings.ResultExchangeName, type: ExchangeType.Fanout, durable: true,
            cancellationToken: stoppingToken);
        await channel.QueueBindAsync(settings.ResultQueueName, settings.ResultExchangeName, routingKey: "",
            cancellationToken: stoppingToken);
        await channel.QueueBindAsync(settings.SummaryQueueName, settings.ResultExchangeName, routingKey: "",
            cancellationToken: stoppingToken);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false,
            cancellationToken: stoppingToken);

        // Bei jeder Nachricht werden Inhalt und Pflichtfelder geprüft, dann wird sie bestätigt.
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            ProcessDocumentMessage? message;
            try
            {
                message = JsonSerializer.Deserialize<ProcessDocumentMessage>(
                    delivery.Body.Span, JsonSerializerOptions.Web);
                if (message is null || message.MessageId == Guid.Empty || message.DocumentId <= 0
                    || string.IsNullOrWhiteSpace(message.FileName) || string.IsNullOrWhiteSpace(message.Username))
                {
                    throw new JsonException("Invalid document processing message.");
                }
            }
            catch (JsonException exception)
            {
                logger.LogWarning(exception, "Rejected invalid OCR message {MessageId}.",
                    delivery.BasicProperties.MessageId);
                await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            if (string.IsNullOrWhiteSpace(message.ObjectKey))
            {
                logger.LogWarning("Document {DocumentId} has no stored object key.", message.DocumentId);
                await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            byte[] fileContents;
            try
            {
                await using var stream = new MemoryStream();
                var getObjectArgs = new GetObjectArgs()
                    .WithBucket(minioOptions.Value.Bucket)
                    .WithObject(message.ObjectKey)
                    .WithCallbackStream(content => content.CopyToAsync(stream, stoppingToken));
                await minioClient.GetObjectAsync(getObjectArgs, stoppingToken);
                fileContents = stream.ToArray();
            }
            catch (Exception exception)
            {
                logger.LogError(exception,
                    "Could not download object {ObjectKey} for document {DocumentId}; requeuing OCR job.",
                    message.ObjectKey, message.DocumentId);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true,
                    cancellationToken: stoppingToken);
                return;
            }

            string? extractedText = null;
            string? error = null;
            try
            {
                extractedText = await new OcrProcessor().ExtractTextAsync(
                    message.FileName, fileContents, stoppingToken);
            }
            catch (NotSupportedException exception)
            {
                error = exception.Message;
            }
            catch (InvalidDataException exception)
            {
                error = exception.Message;
            }

            var result = new OcrResultMessage(message.MessageId, message.DocumentId, message.FileName,
                message.Username!, error is null, extractedText, error);

            var resultProperties = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                MessageId = message.MessageId.ToString()
            };
            try
            {
                await channel.BasicPublishAsync(
                    exchange: settings.ResultExchangeName,
                    routingKey: "",
                    mandatory: true,
                    basicProperties: resultProperties,
                    body: JsonSerializer.SerializeToUtf8Bytes(result, JsonSerializerOptions.Web),
                    cancellationToken: stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Could not publish OCR result for document {DocumentId}; retrying.",
                    message.DocumentId);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true,
                    cancellationToken: stoppingToken);
                return;
            }

            logger.LogInformation(
                "Published OCR result {MessageId} for document {DocumentId} to {QueueName}; succeeded: {Succeeded}.",
                message.MessageId, message.DocumentId, settings.ResultExchangeName, error is null);

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false,
                cancellationToken: stoppingToken);
        };

        await channel.BasicConsumeAsync(queue: settings.QueueName, autoAck: false,
            consumer: consumer, cancellationToken: stoppingToken);
        logger.LogInformation("OCR worker is waiting for messages on {QueueName}.", settings.QueueName);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
