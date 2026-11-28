using Bll.@new.Search;
using Dal;
using IndexingWorker;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Models.Messaging;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMQ"));
builder.Services.Configure<ElasticsearchOptions>(builder.Configuration.GetSection("Elasticsearch"));
builder.Services.AddHttpClient<IDocumentSearchIndex, ElasticsearchDocumentSearchIndex>((provider, client) =>
{
    var settings = provider.GetRequiredService<IOptions<ElasticsearchOptions>>().Value;
    client.BaseAddress = new Uri(settings.Endpoint);
    client.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")
        ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.")));
builder.Services.AddScoped<IDocumentRepository, EntityFrameworkDocumentRepository>();
builder.Services.AddScoped<IndexingService>();
builder.Services.AddHostedService<Worker>();

await builder.Build().RunAsync();
