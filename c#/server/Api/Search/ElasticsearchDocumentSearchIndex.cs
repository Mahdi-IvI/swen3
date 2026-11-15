using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bll.@new.Search;
using Microsoft.Extensions.Options;
using Models;

namespace Api.Search;

public sealed class ElasticsearchDocumentSearchIndex(
    HttpClient httpClient,
    IOptions<ElasticsearchOptions> options) : IDocumentSearchIndex
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string indexName = Uri.EscapeDataString(options.Value.IndexName.ToLowerInvariant());
    private readonly SemaphoreSlim initializationLock = new(1, 1);
    private volatile bool indexReady;

    public async Task EnsureIndexAsync(CancellationToken cancellationToken = default)
    {
        if (indexReady) return;
        await initializationLock.WaitAsync(cancellationToken);
        try
        {
            if (indexReady) return;

            using var existsResponse = await httpClient.SendAsync(
                new HttpRequestMessage(HttpMethod.Head, indexName), cancellationToken);
            if (existsResponse.StatusCode == HttpStatusCode.NotFound)
            {
                var definition = new
                {
                    settings = new { number_of_shards = 1, number_of_replicas = 0 },
                    mappings = new
                    {
                        properties = new
                        {
                            id = new { type = "integer" },
                            username = new { type = "keyword" },
                            name = new { type = "text" },
                            description = new { type = "text" },
                            fileName = new { type = "text" },
                            ocrText = new { type = "text" },
                            containingFolder = new { type = "integer" }
                        }
                    }
                };
                using var createResponse = await httpClient.PutAsJsonAsync(
                    indexName, definition, JsonOptions, cancellationToken);
                createResponse.EnsureSuccessStatusCode();
            }
            else
            {
                existsResponse.EnsureSuccessStatusCode();
            }

            indexReady = true;
        }
        finally
        {
            initializationLock.Release();
        }
    }

    public async Task IndexAsync(Document document, CancellationToken cancellationToken = default)
    {
        await EnsureIndexAsync(cancellationToken);
        var entry = SearchEntry.FromDocument(document);
        using var response = await httpClient.PutAsJsonAsync(
            $"{indexName}/_doc/{GetDocumentKey(document.Username, document.Id)}?refresh=wait_for",
            entry, JsonOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteAsync(string username, int documentId, CancellationToken cancellationToken = default)
    {
        await EnsureIndexAsync(cancellationToken);
        using var response = await httpClient.DeleteAsync(
            $"{indexName}/_doc/{GetDocumentKey(username, documentId)}?refresh=wait_for", cancellationToken);
        if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<int>> SearchAsync(
        string username, string searchText, CancellationToken cancellationToken = default)
    {
        await EnsureIndexAsync(cancellationToken);
        var request = new
        {
            size = 1000,
            _source = new[] { "id" },
            query = new
            {
                @bool = new
                {
                    filter = new[] { new { term = new Dictionary<string, string> { ["username"] = username } } },
                    must = new[]
                    {
                        new
                        {
                            multi_match = new
                            {
                                query = searchText,
                                fields = new[] { "name^3", "description^2", "fileName^2", "ocrText" },
                                type = "best_fields",
                                fuzziness = "AUTO"
                            }
                        }
                    }
                }
            }
        };

        using var response = await httpClient.PostAsJsonAsync(
            $"{indexName}/_search", request, JsonOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(responseStream, cancellationToken: cancellationToken);
        return json.RootElement.GetProperty("hits").GetProperty("hits").EnumerateArray()
            .Select(hit => hit.GetProperty("_source").Deserialize<SearchEntry>(JsonOptions)!.Id)
            .Distinct()
            .ToArray();
    }

    private static string GetDocumentKey(string username, int documentId)
    {
        var encodedUsername = Convert.ToBase64String(Encoding.UTF8.GetBytes(username))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{encodedUsername}-{documentId}";
    }

    private sealed class SearchEntry
    {
        [JsonPropertyName("id")] public int Id { get; init; }
        [JsonPropertyName("username")] public string Username { get; init; } = string.Empty;
        [JsonPropertyName("name")] public string Name { get; init; } = string.Empty;
        [JsonPropertyName("description")] public string Description { get; init; } = string.Empty;
        [JsonPropertyName("fileName")] public string FileName { get; init; } = string.Empty;
        [JsonPropertyName("ocrText")] public string? OcrText { get; init; }
        [JsonPropertyName("containingFolder")] public int? ContainingFolder { get; init; }

        public static SearchEntry FromDocument(Document document) => new()
        {
            Id = document.Id,
            Username = document.Username,
            Name = document.Name,
            Description = document.Description,
            FileName = document.FileName,
            OcrText = document.OcrText,
            ContainingFolder = document.ContainingFolder
        };
    }
}
