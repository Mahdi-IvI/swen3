using Api.DTOs;
using AutoMapper;
using Api.Storage;
using Api.Validation;
using Bll.@new;
using Bll.@new.Exceptions;
using Models;

namespace Api.Controllers;

using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[Route("api/[controller]")]
[ApiController]
[Authorize]
// HTTP-Schnittstelle für Dokumente; alle Endpunkte benötigen ein gültiges JWT.
public class DocumentsController(
    IDocumentService documentService,
    IDocumentObjectStore objectStore,
    ILogger<DocumentsController> logger,
    IMapper mapper)
    : ControllerBase
{
    private const long MaxUploadBytes = 15L * 1024 * 1024;
    private const long MaxUploadRequestBytes = 16L * 1024 * 1024;

    [HttpGet]
    // Gibt nur Dokumente des angemeldeten Benutzers zurück.
    public async Task<ActionResult<IEnumerable<DocumentDto>>> GetAll()
    {
        var username = GetUsername();
        if (username == null)
        {
            return Unauthorized();
        }

        var documents = await documentService.FindMatchingDocumentsAsync(username);

        return Ok(mapper.Map<List<DocumentDto>>(documents));
    }

    [HttpGet("search")]
    // Sucht Dokumente des Benutzers nach dem übergebenen Suchbegriff.
    public async Task<ActionResult<IEnumerable<DocumentDto>>> Search(
        [FromQuery(Name = "term"), Required] string searchText)
    {
        var username = GetUsername();
        if (username == null)
        {
            return Unauthorized();
        }

        var documents = await documentService.FindMatchingDocumentsAsync(username, searchText);

        return Ok(mapper.Map<List<DocumentDto>>(documents));
    }

    [HttpGet("{id:int}")]
    // Lädt ein einzelnes Dokument; fremde oder unbekannte IDs erscheinen als nicht gefunden.
    public async Task<ActionResult<DocumentDto>> GetById(int id)
    {
        var username = GetUsername();
        if (username == null)
        {
            return Unauthorized();
        }

        try
        {
            return Ok(mapper.Map<DocumentDto>(await documentService.GetDocumentByIdAsync(username, id)));
        }
        catch (DocumentNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost]
    // Erstellt ein Dokument und gibt den gespeicherten Datensatz zurück.
    public async Task<ActionResult<DocumentDto>> Insert([FromBody] DocumentDto documentDto)
    {
        var username = GetUsername();
        if (username == null)
        {
            return Unauthorized();
        }

        try
        {
            var document = mapper.Map<Document>(documentDto);
            document.Username = username;
            document.Id = 0;
            document = await documentService.InsertDocumentAsync(username, document);
            var createdDocument = mapper.Map<DocumentDto>(document);

            logger.LogInformation("User {Username} created Document {DocumentId}.", username, createdDocument.Id);

            return Created($"/api/documents/{createdDocument.Id}", createdDocument);
        }
        catch (DocumentAlreadyExistsException e)
        {
            logger.LogWarning(e, "User {Username} tried to create a duplicate Document.", username);
            return Conflict(e.Message);
        }
        catch (FolderNotFoundException e)
        {
            return NotFound(e.Message);
        }
    }

    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxUploadRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadRequestBytes)]
    public async Task<ActionResult<DocumentDto>> Upload(
        [FromForm] DocumentUploadRequest request,
        CancellationToken cancellationToken)
    {
        var username = GetUsername();
        if (username is null)
        {
            return Unauthorized();
        }

        if (request.File.Length is <= 0 or > MaxUploadBytes)
        {
            return BadRequest("File must be between 1 byte and 15 MB.");
        }

        var fileName = request.File.FileName.Replace('\\', '/').Split('/').Last();
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return BadRequest("File name is required.");
        }

        await using var uploadedStream = request.File.OpenReadStream();
        await using var fileBuffer = new MemoryStream();
        await uploadedStream.CopyToAsync(fileBuffer, cancellationToken);
        var fileContents = fileBuffer.ToArray();
        var validationError = DocumentFileValidator.Validate(fileName, fileContents);
        if (validationError is not null)
        {
            return BadRequest(validationError);
        }

        var objectKey = $"{Guid.NewGuid():N}{Path.GetExtension(fileName)}";
        var document = new Document
        {
            Id = 0,
            Username = username,
            Name = request.Name,
            Description = request.Description,
            FileName = fileName,
            SizeBytes = request.File.Length,
            ObjectKey = objectKey,
            ContainingFolder = request.ContainingFolder
        };
        var objectUploaded = false;

        try
        {
            await using var stream = new MemoryStream(fileContents, writable: false);
            await objectStore.UploadAsync(objectKey, stream, request.File.Length,
                DocumentFileValidator.GetContentType(fileName),
                cancellationToken);
            objectUploaded = true;

            var savedDocument = await documentService.InsertDocumentAsync(username, document);
            var createdDocument = mapper.Map<DocumentDto>(savedDocument);
            logger.LogInformation("User {Username} uploaded document {DocumentId} to object {ObjectKey}.",
                username, savedDocument.Id, objectKey);
            return Created($"/api/documents/{savedDocument.Id}", createdDocument);
        }
        catch (FolderNotFoundException exception)
        {
            await TryDeleteUploadedObjectAsync(objectKey, objectUploaded, cancellationToken);
            return NotFound(exception.Message);
        }
        catch (DocumentAlreadyExistsException exception)
        {
            await TryDeleteUploadedObjectAsync(objectKey, objectUploaded, cancellationToken);
            return Conflict(exception.Message);
        }
        catch
        {
            if (document.Id > 0)
            {
                try
                {
                    await documentService.RemoveDocumentAsync(username, document.Id);
                }
                catch (Exception cleanupException)
                {
                    logger.LogError(cleanupException,
                        "Could not remove document {DocumentId} after upload failure.", document.Id);
                }
            }

            await TryDeleteUploadedObjectAsync(objectKey, objectUploaded, cancellationToken);
            throw;
        }
    }

    [HttpPut("{id:int}")]
    // Aktualisiert ein Dokument und prüft, dass Pfad-ID und Body-ID zusammenpassen.
    public async Task<ActionResult<DocumentDto>> Update(int id, [FromBody] DocumentDto documentDto)
    {
        var username = GetUsername();
        if (username == null)
        {
            return Unauthorized();
        }

        if (documentDto.Id != 0 && documentDto.Id != id)
        {
            logger.LogWarning("User {Username} sent mismatched route id {RouteId} for document {DocumentId}.",
                username, documentDto.Id, id);
            return BadRequest("Route id does not match Document id.");
        }

        documentDto.Id = id;

        try
        {
            var document = mapper.Map<Document>(documentDto);
            document.Username = username;
            document = await documentService.UpdateDocumentAsync(username, document);
            logger.LogInformation("User {Username} updated Document {DocumentId}.", username, id);
            return Ok(mapper.Map<DocumentDto>(document));
        }
        catch (DocumentNotFoundException e)
        {
            logger.LogWarning(e, "User {Username} tried to update missing document {DocumentId}.", username, id);
            return NotFound(e.Message);
        }
        catch (FolderNotFoundException e)
        {
            return NotFound(e.Message);
        }
    }

    [HttpDelete("{id:int}")]
    // Löscht das Dokument des angemeldeten Benutzers.
    public async Task<ActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var username = GetUsername();
        if (username == null)
        {
            return Unauthorized();
        }

        try
        {
            var document = await documentService.GetDocumentByIdAsync(username, id);
            if (!string.IsNullOrWhiteSpace(document.ObjectKey))
            {
                // Den Schlüssel für einen erneuten Löschversuch behalten, falls MinIO nicht erreichbar ist.
                await objectStore.DeleteAsync(document.ObjectKey, cancellationToken);
            }

            await documentService.RemoveDocumentAsync(username, id);
            logger.LogInformation("User {Username} deleted Document {DocumentId}.", username, id);
            return NoContent();
        }
        catch (DocumentNotFoundException e)
        {
            logger.LogWarning(e, "User {Username} tried to delete missing Document {DocumentId}.", username, id);
            return NotFound(e.Message);
        }
    }

    private string? GetUsername()
    {
        return User.FindFirstValue(ClaimTypes.Name);
    }

    private async Task TryDeleteUploadedObjectAsync(
        string objectKey, bool objectUploaded, CancellationToken cancellationToken)
    {
        if (!objectUploaded)
        {
            return;
        }

        try
        {
            await objectStore.DeleteAsync(objectKey, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not clean up uploaded object {ObjectKey}.", objectKey);
        }
    }
}
