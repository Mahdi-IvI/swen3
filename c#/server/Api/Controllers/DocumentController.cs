using Api.DTOs;
using AutoMapper;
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
public class DocumentsController(IDocumentService documentService, ILogger<DocumentsController> logger, IMapper mapper)
    : ControllerBase
{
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
    public async Task<ActionResult> Delete(int id)
    {
        var username = GetUsername();
        if (username == null)
        {
            return Unauthorized();
        }

        try
        {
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
}
