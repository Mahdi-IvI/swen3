using Models;

namespace Bll.@new;

// Vertrag für Regeln und Abläufe rund um Dokumente.
public interface IDocumentService
{
    Task<Document> InsertDocumentAsync(string username, Document newDocument);
    Task<Document> GetDocumentByIdAsync(string username, int documentId);
    Task SaveExtractedTextAsync(string username, int documentId, string extractedText);
    Task<Document> UpdateDocumentAsync(string username, Document document);
    Task RemoveDocumentAsync(string username, int documentId);
    Task<IEnumerable<Document>> FindMatchingDocumentsAsync(string username, string? searchText = null);
}
