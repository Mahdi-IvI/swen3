using Bll.@new.Exceptions;
using Bll.@new.Messaging;
using Dal;
using Models;
using Models.Messaging;

namespace Bll.@new;

public class DocumentService(
    IDocumentRepository documentRepository,
    IFolderRepository folderRepository,
    IDocumentMessagePublisher messagePublisher) : IDocumentService
{
    // Speichert das Dokument und stößt danach die weitere Verarbeitung über eine Nachricht an.
    public async Task<Document> InsertDocumentAsync(string username, Document newDocument)
    {
        newDocument.Username = username;
        await ValidateFolderAsync(username, newDocument.ContainingFolder);
        try
        {
            await documentRepository.InsertDocumentAsync(username, newDocument);
        }
        catch (DuplicateKeyException e)
        {
            throw new DocumentAlreadyExistsException(
                $"Document with ID '{newDocument.Id}' already exists for user '{username}'.",
                e);
        }

        await messagePublisher.PublishAsync(
            new ProcessDocumentMessage(Guid.NewGuid(), newDocument.Id, newDocument.FileName, newDocument.ObjectKey));

        return newDocument;
    }

    // Sucht ein Dokument nur im Bereich des angegebenen Benutzers.
    public async Task<Document> GetDocumentByIdAsync(string username, int documentId)
    {
        return await documentRepository.GetDocumentByIdAsync(username, documentId)
               ?? throw new DocumentNotFoundException(
                   $"Document with ID '{documentId}' not found for user '{username}'.");
    }

    // Prüft den Zielordner und speichert Änderungen für dieses Dokument.
    public async Task<Document> UpdateDocumentAsync(string username, Document document)
    {
        document.Username = username;
        await ValidateFolderAsync(username, document.ContainingFolder);

        try
        {
            await documentRepository.UpdateDocumentAsync(username, document);
        }
        catch (KeyNotFoundException e)
        {
            throw new DocumentNotFoundException($"Document with ID '{document.Id}' not found for user '{username}'.",
                e);
        }

        return document;
    }

    // Löscht das Dokument oder meldet, dass es für diesen Benutzer nicht existiert.
    public async Task RemoveDocumentAsync(string username, int documentId)
    {
        if (!await documentRepository.DeleteDocumentAsync(username, documentId))
        {
            throw new DocumentNotFoundException($"Document with ID '{documentId}' not found for user '{username}'.");
        }
    }

    // Lädt die eigenen Dokumente und filtert bei Bedarf nach Name, Beschreibung oder Dateiname.
    public async Task<IEnumerable<Document>> FindMatchingDocumentsAsync(string username, string? searchText = null)
    {
        var documents = (await documentRepository.GetAllDocumentsAsync(username)).ToList();

        if (string.IsNullOrWhiteSpace(searchText))
        {
            return documents;
        }

        var cleanSearchText = searchText.Trim();

        return documents
            .Where(d => DocumentMatchesSearch(d, cleanSearchText));
    }


    private static bool DocumentMatchesSearch(Document document, string searchText)
    {
        return ContainsSearchText(document.Name, searchText)
               || ContainsSearchText(document.Description, searchText)
               || ContainsSearchText(document.FileName, searchText);
    }

    private static bool ContainsSearchText(string value, string searchText)
    {
        return value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
    }

    // Verhindert, dass ein Dokument einem fremden oder nicht vorhandenen Ordner zugeordnet wird.
    private async Task ValidateFolderAsync(string username, int? folderId)
    {
        if (folderId is int id && await folderRepository.GetFolderByIdAsync(username, id) is null)
        {
            throw new FolderNotFoundException($"Folder with ID '{id}' not found for user '{username}'.");
        }
    }
}
