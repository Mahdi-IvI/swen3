using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;

namespace Api.Storage;

public sealed class MinioDocumentObjectStore(
    IMinioClient client,
    IOptions<MinioOptions> options) : IDocumentObjectStore
{
    public Task UploadAsync(string objectKey, Stream content, long size, string contentType,
        CancellationToken cancellationToken = default)
    {
        var args = new PutObjectArgs()
            .WithBucket(options.Value.Bucket)
            .WithObject(objectKey)
            .WithStreamData(content)
            .WithObjectSize(size)
            .WithContentType(contentType);

        return client.PutObjectAsync(args, cancellationToken);
    }

    public Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        var args = new RemoveObjectArgs()
            .WithBucket(options.Value.Bucket)
            .WithObject(objectKey);

        return client.RemoveObjectAsync(args, cancellationToken);
    }
}
