namespace Models.Messaging;

public record OcrResultMessage(
    Guid MessageId,
    int DocumentId,
    string FileName,
    string Username,
    bool Succeeded,
    string? ExtractedText,
    string? Error = null);
