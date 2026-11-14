using Models.Messaging;
using OcrWorker;

// Erstellt den Worker-Host und liest RabbitMQ-Einstellungen aus der Konfiguration.
var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMQ"));
builder.Services.AddHostedService<Worker>();

// Startet den Hintergrunddienst und lässt ihn bis zum Herunterfahren laufen.
await builder.Build().RunAsync();
