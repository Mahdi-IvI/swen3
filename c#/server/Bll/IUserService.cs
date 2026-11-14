using Models;

namespace Bll.@new;

// Vertrag für Suchen, Registrieren und Ändern von Benutzerkonten.
public interface IUserService
{
    Task<User> GetUserByUsernameAsync(string username);

    Task<User> RegisterUserAsync(string username, string hashedPassword,
        string email, string firstName, string lastName);

    Task<User> UpdateProfileAsync(string username, string firstName, string lastName, string? hashedPassword);
}
