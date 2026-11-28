using Dal;
using GenAiWorker;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Models.Messaging;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMQ"));
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection("Gemini"));
builder.Services.AddHttpClient<GeminiClient>((provider, client) =>
{
    var settings = provider.GetRequiredService<IOptions<GeminiOptions>>().Value;
    client.BaseAddress = new Uri(settings.BaseAddress);
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")
        ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.")));
builder.Services.AddScoped<IDocumentRepository, EntityFrameworkDocumentRepository>();
builder.Services.AddHostedService<Worker>();

await builder.Build().RunAsync();
