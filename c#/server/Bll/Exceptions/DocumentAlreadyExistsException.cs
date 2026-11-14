namespace Bll.@new.Exceptions;

// Fachlicher Fehler: dieses Dokument ist für den Benutzer bereits vorhanden.
public class DocumentAlreadyExistsException : Exception
{
    public DocumentAlreadyExistsException()
    {
    }

    public DocumentAlreadyExistsException(string? message) : base(message)
    {
    }

    public DocumentAlreadyExistsException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
