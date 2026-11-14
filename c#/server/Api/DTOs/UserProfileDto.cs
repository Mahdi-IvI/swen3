using System.ComponentModel.DataAnnotations;

namespace Api.DTOs;

// Profilantwort ohne Passwortdaten, die das Backend an das Frontend zurückgibt.
public class UserProfileDto
{
    [Required]
    public required string Username { get; set; }

    [Required]
    public required string FirstName { get; set; }

    [Required]
    public required string LastName { get; set; }

    [Required]
    [EmailAddress]
    public required string Email { get; set; }
}

// Erlaubte Werte zum Ändern des Profils; Passwort bleibt optional.
public class UpdateProfileDto
{
    [Required]
    public required string FirstName { get; set; }

    [Required]
    public required string LastName { get; set; }

    [StringLength(30, MinimumLength = 8)]
    public string? Password { get; set; }
}
