namespace Bll.@new.Exceptions;

// Fachlicher Fehler: Benutzername oder E-Mail-Adresse ist schon vergeben.
public class UserAlreadyExistsException : Exception
{
    public UserAlreadyExistsException()
    {
    }

    public UserAlreadyExistsException(string? message) : base(message)
    {
    }

    public UserAlreadyExistsException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
