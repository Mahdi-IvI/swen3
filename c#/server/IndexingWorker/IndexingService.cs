using Bll.@new.Search;
using Dal;
using Models.Messaging;

namespace IndexingWorker;

public class IndexingService(IDocumentRepository documents, IDocumentSearchIndex searchIndex)
{
    public async Task ProcessAsync(OcrResultMessage message, CancellationToken cancellationToken = default)
    {
        await documents.SaveExtractedTextAsync(message.Username, message.DocumentId, message.ExtractedText!);
        var document = await documents.GetDocumentByIdAsync(message.Username, message.DocumentId)
            ?? throw new KeyNotFoundException($"Document {message.DocumentId} was deleted.");

        // Fehler weitergeben: Der Worker bestätigt die Nachricht erst nach erfolgreicher Indexierung.
        await searchIndex.IndexAsync(document, cancellationToken);
    }
}
