namespace Models.Messaging;

// Kleine Nachricht mit den Angaben, die der OCR-Worker zum Dokumentauftrag braucht.
public record ProcessDocumentMessage(
    Guid MessageId, int DocumentId, string FileName, string? ObjectKey = null, string? Username = null);
