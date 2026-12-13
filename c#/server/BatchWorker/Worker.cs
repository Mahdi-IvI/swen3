using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using Npgsql;

namespace BatchWorker;

internal sealed class BatchOptions
{
    public TimeOnly DailyAt { get; set; } = new(1, 0);
    public string InputDirectory { get; set; } = "batch-data/input";
    public string ArchiveDirectory { get; set; } = "batch-data/archive";
    public string FilePattern { get; set; } = "access-*.xml";
    public bool RunOnStartup { get; set; }
}

internal sealed class Worker(
    IOptions<BatchOptions> options,
    NpgsqlDataSource dataSource,
    ILogger<Worker> logger) : BackgroundService
{
    private readonly BatchOptions settings = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var input = Path.TrimEndingDirectorySeparator(Path.GetFullPath(settings.InputDirectory));
        var archive = Path.TrimEndingDirectorySeparator(Path.GetFullPath(settings.ArchiveDirectory));
        if (input == archive)
        {
            throw new InvalidOperationException("The batch input and archive must be different folders.");
        }

        if (settings.RunOnStartup)
        {
            await RunBatchAsync(input, archive, stoppingToken);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var now = DateTime.UtcNow;
            var nextRun = now.Date.Add(settings.DailyAt.ToTimeSpan());
            if (nextRun <= now)
            {
                nextRun = nextRun.AddDays(1);
            }

            logger.LogInformation("Next access log import at {NextRun:yyyy-MM-dd HH:mm} UTC.", nextRun);
            await Task.Delay(nextRun - now, stoppingToken);
            await RunBatchAsync(input, archive, stoppingToken);
        }
    }

    private async Task RunBatchAsync(string input, string archive, CancellationToken cancellationToken)
    {
        try
        {
            Directory.CreateDirectory(input);
            Directory.CreateDirectory(archive);
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            await using var createTable = new NpgsqlCommand("""
                CREATE TABLE IF NOT EXISTS access_logs (
                    source text NOT NULL,
                    event_id text NOT NULL,
                    accessed_at timestamptz NOT NULL,
                    username text NOT NULL,
                    document_id text NOT NULL,
                    action text NOT NULL,
                    PRIMARY KEY (source, event_id)
                )
                """, connection);
            await createTable.ExecuteNonQueryAsync(cancellationToken);

            foreach (var file in Directory.EnumerateFiles(input, settings.FilePattern))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var inserted = await ImportFileAsync(connection, file, cancellationToken);
                    var archivePath = Path.Combine(archive, Path.GetFileName(file));
                    if (File.Exists(archivePath))
                    {
                        archivePath = Path.Combine(archive, $"{Guid.NewGuid():N}{Path.GetExtension(file)}");
                    }

                    File.Move(file, archivePath);
                    logger.LogInformation("Archived {FileName} with {Inserted} new access events.",
                        Path.GetFileName(file), inserted);
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    logger.LogError(exception, "Could not process {FileName}. It will be retried on the next run.",
                        Path.GetFileName(file));
                }
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Access log import failed. It will be retried on the next run.");
        }
    }

    private static async Task<int> ImportFileAsync(
        NpgsqlConnection connection, string file, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(file);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            Async = true,
            DtdProcessing = DtdProcessing.Prohibit
        });
        var xml = await XDocument.LoadAsync(reader, LoadOptions.None, cancellationToken);
        var root = xml.Root;
        if (root is null || root.Name != "accessLogs")
        {
            throw new InvalidDataException("Expected an accessLogs root element.");
        }

        var source = RequiredAttribute(root, "source");
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var inserted = 0;
        foreach (var entry in root.Elements())
        {
            if (entry.Name != "access")
            {
                throw new InvalidDataException($"Unexpected element '{entry.Name}' in accessLogs.");
            }

            await using var insert = new NpgsqlCommand("""
                INSERT INTO access_logs (source, event_id, accessed_at, username, document_id, action)
                VALUES (@source, @event_id, @accessed_at, @username, @document_id, @action)
                ON CONFLICT (source, event_id) DO NOTHING
                """, connection, transaction);
            insert.Parameters.AddWithValue("source", source);
            insert.Parameters.AddWithValue("event_id", RequiredAttribute(entry, "id"));
            insert.Parameters.AddWithValue("accessed_at",
                XmlConvert.ToDateTimeOffset(RequiredAttribute(entry, "timestamp")).UtcDateTime);
            insert.Parameters.AddWithValue("username", RequiredAttribute(entry, "username"));
            insert.Parameters.AddWithValue("document_id", RequiredAttribute(entry, "documentId"));
            insert.Parameters.AddWithValue("action", RequiredAttribute(entry, "action"));
            inserted += await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return inserted;
    }

    private static string RequiredAttribute(XElement element, string name)
    {
        var value = element.Attribute(name)?.Value.Trim();
        return string.IsNullOrEmpty(value)
            ? throw new InvalidDataException($"Element '{element.Name}' requires attribute '{name}'.")
            : value;
    }
}
