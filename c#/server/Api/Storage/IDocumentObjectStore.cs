namespace Api.Storage;

public interface IDocumentObjectStore
{
    Task UploadAsync(string objectKey, Stream content, long size, string contentType,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default);
}
