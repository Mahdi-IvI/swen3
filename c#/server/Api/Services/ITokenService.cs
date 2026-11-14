using Models;

namespace Api.Services;

// Abstraktion zum Erzeugen von Anmelde-Tokens.
public interface ITokenService
{
    string GenerateToken(User user);
}
