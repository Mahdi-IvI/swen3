using System.ComponentModel.DataAnnotations;

namespace Api.DTOs;

// Antwortformat, in dem das Login- oder Registrierungs-Token an das Frontend geht.
public class TokenDto
{
    [Required] public required string Token { get; set; }
}
