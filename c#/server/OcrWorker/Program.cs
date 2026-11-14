using Models.Messaging;
using Minio;
using OcrWorker.Storage;
using OcrWorker;

// Erstellt den Worker-Host und liest RabbitMQ-Einstellungen aus der Konfiguration.
var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMQ"));
var minioOptions = builder.Configuration.GetSection("MinIO").Get<MinioStorageOptions>()
                   ?? throw new InvalidOperationException("MinIO settings are required.");
builder.Services.Configure<MinioStorageOptions>(builder.Configuration.GetSection("MinIO"));
builder.Services.AddSingleton<IMinioClient>(_ => new MinioClient()
    .WithEndpoint(minioOptions.Endpoint)
    .WithCredentials(minioOptions.AccessKey, minioOptions.SecretKey)
    .WithSSL(minioOptions.UseSSL)
    .Build());
builder.Services.AddHostedService<Worker>();

// Startet den Hintergrunddienst und lässt ihn bis zum Herunterfahren laufen.
await builder.Build().RunAsync();
