using Microsoft.EntityFrameworkCore;
using Models;
using Npgsql;

namespace Dal;

public class EntityFrameworkDocumentRepository(AppDbContext dbContext) : IDocumentRepository
{
    // Dieses Repository liest und schreibt Dokumente mit Entity Framework.
    public async Task<IEnumerable<Document>> GetAllDocumentsAsync(string username)
    {
        return await dbContext.Documents.AsNoTracking().Where(f => f.Username == username).ToListAsync();
    }

    public async Task<IEnumerable<Document>> GetDocumentsByIdsAsync(string username, IReadOnlyList<int> documentIds)
    {
        if (documentIds.Count == 0) return [];
        var documents = await dbContext.Documents.AsNoTracking()
            .Where(document => document.Username == username && documentIds.Contains(document.Id))
            .ToListAsync();
        var byId = documents.ToDictionary(document => document.Id);
        return documentIds.Where(byId.ContainsKey).Select(id => byId[id]).ToArray();
    }

    public async Task<Document?> GetDocumentByIdAsync(string username, int documentId)
    {
        return await dbContext.Documents.SingleOrDefaultAsync(f => f.Username == username && f.Id == documentId);
    }

    public async Task InsertDocumentAsync(string username, Document document)
    {
        document.Username = username;

        try
        {
            dbContext.Documents.Add(document);
            await dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            dbContext.ChangeTracker.Clear();
            throw new DuplicateKeyException($"Document with ID '{document.Id}' already exists", e);
        }
    }

    public async Task SaveExtractedTextAsync(string username, int documentId, string extractedText)
    {
        var document = await GetDocumentByIdAsync(username, documentId);
        if (document is null)
        {
            throw new KeyNotFoundException($"Document with Id '{documentId}' for user '{username}' not found.");
        }

        document.OcrText = extractedText;
        await dbContext.SaveChangesAsync();
    }

    public async Task<bool> SaveSummaryAsync(
        string username, int documentId, string summary, CancellationToken cancellationToken)
    {
        var updated = await dbContext.Documents
            .Where(document => document.Username == username && document.Id == documentId && document.Summary == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(document => document.Summary, summary), cancellationToken);
        return updated > 0;
    }

    public async Task UpdateDocumentAsync(string username, Document document)
    {
        var updateDocument = await GetDocumentByIdAsync(username, document.Id);
        if (updateDocument == null)
        {
            throw new KeyNotFoundException($"Document with Id '{document.Id}' for user '{username}' not found.");
        }

        updateDocument.Name = document.Name;
        updateDocument.Description = document.Description;
        updateDocument.FileName = document.FileName;
        updateDocument.SizeBytes = document.SizeBytes;
        updateDocument.ContainingFolder = document.ContainingFolder;

        try
        {
            await dbContext.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new KeyNotFoundException($"Document with Id '{document.Id}' for user '{username}' not found.", e);
        }
    }

    public async Task<bool> DeleteDocumentAsync(string username, int documentId)
    {
        var document = await GetDocumentByIdAsync(username, documentId);
        if (document == null)
        {
            return false;
        }

        dbContext.Documents.Remove(document);
        try
        {
            await dbContext.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }

        return true;
    }
}
