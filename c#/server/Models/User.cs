namespace Models;

// Internes Benutzer-Modell; gespeichert wird ein Passwort-Hash statt des Klartextpassworts.
public class User
{
    public required int Id { get; set; }
    public required string Username { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string Email { get; set; }
    public required string HashedPassword { get; set; }
}
