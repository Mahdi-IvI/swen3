namespace Bll.@new.Exceptions;

// Fachlicher Fehler: dieser Ordner ist für den Benutzer bereits vorhanden.
public class FolderAlreadyExistsException : Exception
{
    public FolderAlreadyExistsException()
    {
    }

    public FolderAlreadyExistsException(string? message) : base(message)
    {
    }

    public FolderAlreadyExistsException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
