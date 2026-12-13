using System.Text;
using Api;
using Api.Exceptions;
using Api.Messaging;
using Api.Services;
using Api.Storage;
using Bll.@new;
using Bll.@new.Messaging;
using Bll.@new.Search;
using Dal;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Minio;
using Models.Messaging;


// Erstellt den Webserver und liest Einstellungen aus Dateien und Umgebungsvariablen.
var builder = WebApplication.CreateBuilder(args);

builder.Configuration
    .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

builder.Logging.AddLog4Net("log4net.config");

// Add services to the container.
var jwtSection = builder.Configuration.GetSection(JwtOptions.Jwt);
builder.Services
    .AddOptions<JwtOptions>()
    .Bind(jwtSection)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMQ"));
builder.Services.AddScoped<IDocumentMessagePublisher, RabbitMqDocumentMessagePublisher>();

var elasticsearchSection = builder.Configuration.GetSection("Elasticsearch");
builder.Services.Configure<ElasticsearchOptions>(elasticsearchSection);
builder.Services.AddHttpClient<IDocumentSearchIndex, ElasticsearchDocumentSearchIndex>((provider, client) =>
{
    var settings = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ElasticsearchOptions>>().Value;
    client.BaseAddress = new Uri(settings.Endpoint);
    client.Timeout = TimeSpan.FromSeconds(20);
});

var minioOptions = builder.Configuration.GetSection("MinIO").Get<MinioOptions>()
                   ?? throw new InvalidOperationException("MinIO settings are required.");
builder.Services.Configure<MinioOptions>(builder.Configuration.GetSection("MinIO"));
builder.Services.AddSingleton<IMinioClient>(_ => new MinioClient()
    .WithEndpoint(minioOptions.Endpoint)
    .WithCredentials(minioOptions.AccessKey, minioOptions.SecretKey)
    .WithSSL(minioOptions.UseSSL)
    .Build());
builder.Services.AddSingleton<IDocumentObjectStore, MinioDocumentObjectStore>();

// Registriert Services und Repositories, die ASP.NET später per Konstruktor bereitstellt.
builder.Services.AddScoped<IPasswordHashingService, PasswordHashingService>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IDocumentService, DocumentService>();
builder.Services.AddScoped<IFolderService, FolderService>();
builder.Services.AddScoped<IUserRepository, EntityFrameworkUserRepository>();
builder.Services.AddScoped<IDocumentRepository, EntityFrameworkDocumentRepository>();
builder.Services.AddScoped<IFolderRepository, EntityFrameworkFolderRepository>();

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")
                      ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required."));
    if (!builder.Environment.IsDevelopment()) return; // check for development environment
    options.EnableSensitiveDataLogging();
    options.LogTo(Console.WriteLine, LogLevel.Information);
});

builder.Services.AddAutoMapper(cfg =>
{
    cfg.AddProfile<MapperConfig>();
});

builder.Services.AddControllers();
builder.Services.AddCors();

// Prüft JWTs, die geschützte Endpunkte im Authorization-Header erwarten.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        var jwtOptions = jwtSection.Get<JwtOptions>()!;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey))
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddOpenApi();

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter your JWT token here. Example: Bearer eyJhbGciOi..."
    });
    options.OperationFilter<BearerSecurityRequirementsOperationFilter>();
});

// Ab hier wird die Reihenfolge der Verarbeitung eingehender HTTP-Anfragen festgelegt.
var app = builder.Build();


// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    app.UseSwagger();
    app.UseSwaggerUI();

    // Enable CORS for development
    app.UseCors(policy =>
    {
        policy.WithOrigins("http://localhost:4200") // Angular dev server
            .AllowAnyMethod()
            .AllowAnyHeader();
    });

    // In der Entwicklung wird die Datenbank angelegt und bei Bedarf ein Test-Admin erstellt.
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;

    var context = services.GetRequiredService<AppDbContext>();
    if (!context.Database.EnsureCreated() &&
        !context.Database.SqlQuery<bool>($"""SELECT to_regclass('"Documents"') IS NOT NULL AS "Value" """).Single())
    {
        // Der Batch-Worker kann seine Tabelle anlegen, bevor die API zum ersten Mal startet.
        context.GetService<IRelationalDatabaseCreator>().CreateTables();
    }

    context.Database.ExecuteSqlRaw(
        "ALTER TABLE \"Documents\" ADD COLUMN IF NOT EXISTS \"ObjectKey\" text NULL;");
    context.Database.ExecuteSqlRaw(
        "ALTER TABLE \"Documents\" ADD COLUMN IF NOT EXISTS \"OcrText\" text NULL;");
    context.Database.ExecuteSqlRaw(
        "ALTER TABLE \"Documents\" ADD COLUMN IF NOT EXISTS \"Summary\" text NULL;");

    if (!context.Users.Any(user => user.Username == "admin"))
    {
        var passwordHashingService = services.GetRequiredService<IPasswordHashingService>();
        context.Users.Add(new Models.User
        {
            Id = 0,
            Username = "admin",
            FirstName = "admin",
            LastName = "admin",
            Email = "admin@admin.com",
            HashedPassword = passwordHashingService.Hash("admin123")
        });
        context.SaveChanges();
    }
}

using (var scope = app.Services.CreateScope())
{
    var searchIndex = scope.ServiceProvider.GetRequiredService<IDocumentSearchIndex>();
    var initialized = false;
    for (var attempt = 0; attempt < 30 && !initialized; attempt++)
    {
        try
        {
            await searchIndex.EnsureIndexAsync();
            initialized = true;
        }
        catch (Exception exception) when (attempt < 29
            && exception is HttpRequestException or TaskCanceledException)
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }

    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var existingDocuments = await dbContext.Documents.AsNoTracking().ToListAsync();
    foreach (var document in existingDocuments)
    {
        await searchIndex.IndexAsync(document);
    }
}

// Middleware verarbeitet Fehler, statische Frontend-Dateien und Authentifizierung.
app.UseExceptionHandler();

app.UseDefaultFiles(); // serves wwwroot/index.html at root /
app.UseStaticFiles(); // serves static files from wwwroot

app.UseAuthentication();

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
