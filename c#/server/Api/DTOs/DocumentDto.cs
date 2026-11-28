using System.ComponentModel.DataAnnotations;

namespace Api.DTOs;

// Öffentliches Datenformat für Dokumente in HTTP-Anfragen und -Antworten.
public class DocumentDto
{
    public int Id { get; set; }

    [Required] public required string Name { get; set; }

    [Required] public required string Description { get; set; }

    [Required] public required string FileName { get; set; }

    public long? SizeBytes { get; set; }

    public string? Summary { get; set; }

    public int? ContainingFolder { get; set; }
}
