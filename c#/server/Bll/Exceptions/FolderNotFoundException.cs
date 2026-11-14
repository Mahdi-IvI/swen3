namespace Bll.@new.Exceptions;

// Fachlicher Fehler: der angefragte Ordner wurde nicht gefunden.
public class FolderNotFoundException : Exception
{
    public FolderNotFoundException()
    {
    }

    public FolderNotFoundException(string? message) : base(message)
    {
    }

    public FolderNotFoundException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
