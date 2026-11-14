namespace OcrWorker.Storage;

public sealed class MinioStorageOptions
{
    public string Endpoint { get; set; } = "localhost:9000";
    public string AccessKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
    public string Bucket { get; set; } = "documents";
    public bool UseSSL { get; set; }
}
