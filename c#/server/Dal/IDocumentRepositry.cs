using Models;

namespace Dal;

// Vertrag für die Datenbankoperationen auf Dokumenten.
public interface IDocumentRepository
{
    Task<IEnumerable<Document>> GetAllDocumentsAsync(string username);
    Task<IEnumerable<Document>> GetDocumentsByIdsAsync(string username, IReadOnlyList<int> documentIds);
    Task<Document?> GetDocumentByIdAsync(string username, int documentId);
    Task InsertDocumentAsync(string username, Document document);
    Task SaveExtractedTextAsync(string username, int documentId, string extractedText);
    Task UpdateDocumentAsync(string username, Document document);
    Task<bool> DeleteDocumentAsync(string username, int documentId);
}
