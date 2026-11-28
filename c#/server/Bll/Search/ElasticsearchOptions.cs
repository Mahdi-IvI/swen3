namespace Bll.@new.Search;

public sealed class ElasticsearchOptions
{
    public string Endpoint { get; set; } = "http://localhost:9200";
    public string IndexName { get; set; } = "documents";
}
