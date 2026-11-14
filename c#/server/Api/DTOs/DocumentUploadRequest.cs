using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace Api.DTOs;

public sealed class DocumentUploadRequest
{
    [Required] public required string Name { get; set; }
    [Required] public required string Description { get; set; }
    [Required] public required IFormFile File { get; set; }
    public int? ContainingFolder { get; set; }
}
