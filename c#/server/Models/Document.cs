using System.ComponentModel.DataAnnotations.Schema;

namespace Models;

// Internes Dokumentmodell, das in der Datenbank gespeichert wird.
public class Document
{
    public required int Id { get; set; }
    public required string Username { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public required string FileName { get; set; }
    public long? SizeBytes { get; set; }
    public string? ObjectKey { get; set; }
    [NotMapped] public string Summery { get; set; } = string.Empty;
    public string? OcrText { get; set; }
    public int? ContainingFolder { get; set; }
}
