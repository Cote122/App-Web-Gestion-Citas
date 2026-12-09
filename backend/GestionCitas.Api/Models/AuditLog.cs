using System.ComponentModel.DataAnnotations;
using GestionCitas.Api.Common;

namespace GestionCitas.Api.Models;

/// <summary>
/// HU-33: registro de una operación relevante (quién, cuándo y qué hizo).
/// Solo se agregan filas: la API no permite editar ni borrar registros.
/// </summary>
public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public DateTimeOffset CreatedAt { get; set; } = PeruClock.Now;

    // Sin clave foránea: el registro se conserva aunque cambie el usuario,
    // y los intentos fallidos de inicio de sesión no tienen un usuario conocido.
    public Guid? UserId { get; set; }

    [MaxLength(200)]
    public string? UserName { get; set; }

    [MaxLength(50)]
    public string? UserRole { get; set; }

    [MaxLength(40)]
    public string Category { get; set; } = string.Empty;

    [MaxLength(100)]
    public string Action { get; set; } = string.Empty;

    [MaxLength(500)]
    public string Detail { get; set; } = string.Empty;
}
