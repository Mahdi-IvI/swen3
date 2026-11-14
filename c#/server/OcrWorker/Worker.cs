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
                    || string.IsNullOrWhiteSpace(message.FileName))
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

            // Platzhalter für OCR: Bis zur Implementierung wird derselbe Auftrag zurückgesendet.
            if (!string.IsNullOrWhiteSpace(message.ObjectKey))
            {
                await using var fileContents = new MemoryStream();
                var getObjectArgs = new GetObjectArgs()
                    .WithBucket(minioOptions.Value.Bucket)
                    .WithObject(message.ObjectKey)
                    .WithCallbackStream(stream => stream.CopyToAsync(fileContents, stoppingToken));

                try
                {
                    await minioClient.GetObjectAsync(getObjectArgs, stoppingToken);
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

                logger.LogInformation(
                    "Loaded {FileSizeBytes} bytes for document {DocumentId} from object {ObjectKey}.",
                    fileContents.Length, message.DocumentId, message.ObjectKey);
            }
            else
            {
                logger.LogInformation(
                    "Document {DocumentId} has no stored file object yet; skipping file download.",
                    message.DocumentId);
            }

            logger.LogInformation(
                "OCR placeholder received message {MessageId} for document {DocumentId} ({FileName}).",
                message.MessageId, message.DocumentId, message.FileName);

            var resultProperties = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                MessageId = message.MessageId.ToString()
            };
            await channel.BasicPublishAsync(
                exchange: "",
                routingKey: settings.ResultQueueName,
                mandatory: true,
                basicProperties: resultProperties,
                body: JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web),
                cancellationToken: stoppingToken);

            logger.LogInformation(
                "Published placeholder OCR result {MessageId} for document {DocumentId} to {QueueName}.",
                message.MessageId, message.DocumentId, settings.ResultQueueName);

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false,
                cancellationToken: stoppingToken);
        };

        await channel.BasicConsumeAsync(queue: settings.QueueName, autoAck: false,
            consumer: consumer, cancellationToken: stoppingToken);
        logger.LogInformation("OCR worker is waiting for messages on {QueueName}.", settings.QueueName);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
