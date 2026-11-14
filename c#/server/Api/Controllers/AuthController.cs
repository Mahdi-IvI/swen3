using System.Security.Claims;
using Api.DTOs;
using AutoMapper;
using Api.Services;
using Bll.@new;
using Bll.@new.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Models;

namespace Api.Controllers;

[Route("api/[controller]")]
[ApiController]
// Endpunkte für Login/Registrierung und das eigene Benutzerprofil.
public class AuthController(
    ITokenService tokenService,
    IUserService userService,
    IPasswordHashingService passwordHashingService,
    IMapper mapper)
    : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("login")]
    // Prüft Zugangsdaten und gibt bei Erfolg ein JWT zurück.
    public async Task<ActionResult<TokenDto>> Login([FromBody] CredentialsDto credentials)
    {
        try
        {
            var user = await userService.GetUserByUsernameAsync(credentials.Username);
            if (!passwordHashingService.Verify(user.HashedPassword, credentials.Password))
            {
                return Unauthorized("Invalid credentials");
            }

            return Ok(CreateTokenDto(user));
        }
        catch (UserNotFoundException)
        {
            return Unauthorized("Invalid credentials");
        }
    }

    [AllowAnonymous]
    [HttpPost("register")]
    // Hasht das Passwort, legt den Benutzer an und meldet ihn direkt an.
    public async Task<ActionResult<TokenDto>> Register([FromBody] RegisterDto registration)
    {
        var hashedPassword = passwordHashingService.Hash(registration.Password);

        try
        {
            var user = await userService.RegisterUserAsync(
                registration.Username,
                hashedPassword,
                registration.Email,
                registration.FirstName,
                registration.LastName);

            return Created(string.Empty, CreateTokenDto(user));
        }
        catch (UserAlreadyExistsException)
        {
            return Conflict("Username or email already exists");
        }
    }

    [Authorize]
    [HttpGet("me")]
    // Liefert das Profil der Person, die durch das JWT identifiziert wurde.
    public async Task<ActionResult<UserProfileDto>> GetCurrentUser()
    {
        var username = GetUsername();
        if (username == null)
        {
            return Unauthorized();
        }

        try
        {
            var user = await userService.GetUserByUsernameAsync(username);
            return Ok(mapper.Map<UserProfileDto>(user));
        }
        catch (UserNotFoundException)
        {
            return NotFound();
        }
    }

    [Authorize]
    [HttpPut("me")]
    // Ändert Profilnamen und optional das Passwort des angemeldeten Benutzers.
    public async Task<ActionResult<UserProfileDto>> UpdateCurrentUser([FromBody] UpdateProfileDto profile)
    {
        var username = GetUsername();
        if (username == null)
        {
            return Unauthorized();
        }

        try
        {
            var hashedPassword = string.IsNullOrWhiteSpace(profile.Password)
                ? null
                : passwordHashingService.Hash(profile.Password);
            var user = await userService.UpdateProfileAsync(
                username,
                profile.FirstName,
                profile.LastName,
                hashedPassword);

            return Ok(mapper.Map<UserProfileDto>(user));
        }
        catch (UserNotFoundException)
        {
            return NotFound();
        }
    }

    // Verpackt ein neu erzeugtes Token in das Antwortformat der API.
    private TokenDto CreateTokenDto(User user)
    {
        return new TokenDto { Token = tokenService.GenerateToken(user) };
    }

    // Liest den Benutzernamen aus den geprüften Anmeldedaten des Requests.
    private string? GetUsername()
    {
        return User.FindFirstValue(ClaimTypes.Name);
    }
}
