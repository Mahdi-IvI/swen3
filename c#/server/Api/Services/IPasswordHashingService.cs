namespace Api.Services;

// Vereinheitlicht das Hashen und Prüfen von Passwörtern.
public interface IPasswordHashingService
{
    string Hash(string password);
    bool Verify(string hashedPassword, string providedPassword);
}
