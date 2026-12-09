using System.Security.Claims;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService authService, DniLookupService dniLookup, SessionRevocationService sessions) : ControllerBase
{
    // HU-45: cerrar sesión invalida los tokens ya emitidos para el usuario (todas sus pestañas).
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            sessions.RevokeAll(userId);

        await this.AuditAsync(AuditCategories.Session, "Cierre de sesión", "Cerró su sesión.");
        return NoContent();
    }

    // HU-37: valida el DNI y devuelve el nombre para autocompletar el registro.
    // Tiene límite de consultas por IP para no agotar el plan del servicio externo.
    [HttpGet("dni/{dni}")]
    [EnableRateLimiting("dni")]
    public async Task<IActionResult> LookupDni(string dni, CancellationToken cancellationToken)
    {
        if (dni.Length != 8 || !dni.All(char.IsAsciiDigit))
            return BadRequest(new { message = "El DNI debe tener exactamente 8 números." });

        var result = await dniLookup.LookupAsync(dni, cancellationToken);
        return result.Status switch
        {
            DniLookupStatus.Valid => Ok(new { valid = true, fullName = result.FullName }),
            DniLookupStatus.NotFound => NotFound(new { message = "No encontramos ese DNI. Verifica el número." }),
            _ => StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "No pudimos verificar tu DNI ahora. Intenta en unos minutos." })
        };
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var response = await authService.LoginAsync(request);
        if (response is null)
        {
            // HU-33: el intento fallido se registra con lo que se escribió como usuario (nunca la contraseña).
            await this.AuditAsync(AuditCategories.Session, "Inicio de sesión fallido",
                $"Usuario ingresado: {request.Identifier?.Trim()}");
            return Unauthorized(new { message = "Credenciales no válidas." });
        }

        await this.AuditAsync(AuditCategories.Session, "Inicio de sesión", "Ingresó a la plataforma.",
            new AuditActor(response.User.Id, response.User.FullName, response.User.Role));
        return Ok(response);
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterPatientRequest request)
    {
        var (user, error) = await authService.RegisterPatientAsync(request);
        if (user is null)
            return Conflict(new { message = error });

        await this.AuditAsync(AuditCategories.Account, "Registro de paciente", $"Creó su cuenta de paciente (DNI {user.Dni}).",
            new AuditActor(user.Id, user.FullName, user.Role));
        return Created(string.Empty, new
        {
            message = "Cuenta creada correctamente. Ya puedes iniciar sesión.",
            user
        });
    }
}
