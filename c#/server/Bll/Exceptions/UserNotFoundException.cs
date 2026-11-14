namespace Bll.@new.Exceptions;

// Fachlicher Fehler: das angefragte Benutzerkonto wurde nicht gefunden.
public class UserNotFoundException : Exception
{
    public UserNotFoundException()
    {
    }

    public UserNotFoundException(string? message) : base(message)
    {
    }

    public UserNotFoundException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
