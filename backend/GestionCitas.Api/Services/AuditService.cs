using System.Security.Claims;
using GestionCitas.Api.Data;
using GestionCitas.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace GestionCitas.Api.Services;

/// <summary>HU-33: categorías que se muestran en el filtro de la bitácora.</summary>
public static class AuditCategories
{
    public const string Session = "Sesión";
    public const string Account = "Cuenta";
    public const string Users = "Usuarios";
    public const string Professionals = "Profesionales";
    public const string Specialties = "Especialidades";
    public const string Schedules = "Horarios";
    public const string Appointments = "Citas";
    public const string Requests = "Solicitudes";
    public const string Prescriptions = "Recetas";

    public static readonly IReadOnlyList<string> All =
        [Session, Account, Users, Professionals, Specialties, Schedules, Appointments, Requests, Prescriptions];
}

/// <summary>Quién realizó la acción (si no se indica, se toma del usuario con sesión).</summary>
public record AuditActor(Guid? Id, string? Name, string? Role);

/// <summary>
/// HU-33: guarda registros de auditoría. Usa su propia conexión para no mezclarse
/// con la operación principal: si la bitácora falla (por ejemplo, porque falta la tabla),
/// la operación del usuario igual se completa y el error queda en el log de la API.
/// </summary>
public class AuditService(IServiceScopeFactory scopeFactory, ILogger<AuditService> logger)
{
    public async Task RecordAsync(AuditActor? actor, string category, string action, string detail)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AuditLogs.Add(new AuditLog
            {
                UserId = actor?.Id,
                UserName = Cut(actor?.Name, 200),
                UserRole = Cut(actor?.Role, 50),
                Category = Cut(category, 40)!,
                Action = Cut(action, 100)!,
                Detail = Cut(detail, 500) ?? string.Empty
            });
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "HU-33: no se pudo guardar en la bitácora la acción {Action}.", action);
        }
    }

    private static string? Cut(string? value, int max)
    {
        var text = value?.Trim();
        return text is { Length: > 0 } && text.Length > max ? text[..max] : text;
    }
}

public static class AuditControllerExtensions
{
    /// <summary>Registra la acción con el usuario de la sesión actual (o el indicado).</summary>
    public static Task AuditAsync(this ControllerBase controller, string category, string action, string detail, AuditActor? actor = null)
    {
        // En pruebas unitarias los controladores pueden no tener servicios: entonces no se registra nada.
        var audit = controller.HttpContext?.RequestServices?.GetService<AuditService>();
        if (audit is null) return Task.CompletedTask;

        return audit.RecordAsync(actor ?? CurrentActor(controller.User), category, action, detail);
    }

    public static AuditActor? CurrentActor(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true) return null;
        Guid? id = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : null;
        return new AuditActor(id, user.FindFirstValue(ClaimTypes.Name), user.FindFirstValue(ClaimTypes.Role));
    }
}
