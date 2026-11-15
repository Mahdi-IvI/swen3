using Models;

namespace Bll.@new.Search;

public interface IDocumentSearchIndex
{
    Task EnsureIndexAsync(CancellationToken cancellationToken = default);
    Task IndexAsync(Document document, CancellationToken cancellationToken = default);
    Task DeleteAsync(string username, int documentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<int>> SearchAsync(string username, string searchText,
        CancellationToken cancellationToken = default);
}
