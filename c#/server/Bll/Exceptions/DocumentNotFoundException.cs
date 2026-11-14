namespace Bll.@new.Exceptions;

// Fachlicher Fehler: das angefragte Dokument wurde nicht gefunden.
public class DocumentNotFoundException : Exception
{
    public DocumentNotFoundException()
    {
    }

    public DocumentNotFoundException(string? message) : base(message)
    {
    }

    public DocumentNotFoundException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
