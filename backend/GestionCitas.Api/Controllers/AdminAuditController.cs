using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GestionCitas.Api.Controllers;

/// <summary>
/// HU-33: consulta de la bitácora de auditoría. Solo lectura y solo para el Administrador:
/// no hay rutas para editar ni borrar registros.
/// </summary>
[ApiController]
[Route("api/admin/audit")]
[Authorize(Roles = "Administrador")]
public class AdminAuditController(AppDbContext db) : ControllerBase
{
    private const int PageSize = 15;
    private static readonly TimeSpan PeruOffset = TimeSpan.FromHours(-5);

    [HttpGet("categories")]
    public IActionResult Categories() => Ok(AuditCategories.All);

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] AuditFilter filter, CancellationToken cancellationToken)
    {
        if (filter.From is not null && filter.To is not null && filter.To < filter.From)
            return BadRequest(new { message = "La fecha \"Hasta\" no puede ser anterior a \"Desde\"." });
        if (!string.IsNullOrEmpty(filter.Category) && !AuditCategories.All.Contains(filter.Category))
            return BadRequest(new { message = "Tipo de acción no válido." });
        if ((filter.Search?.Length ?? 0) > 100)
            return BadRequest(new { message = "La búsqueda no puede superar los 100 caracteres." });

        var query = db.AuditLogs.AsNoTracking();

        if (filter.From is not null)
        {
            var fromAt = new DateTimeOffset(filter.From.Value.ToDateTime(TimeOnly.MinValue), PeruOffset);
            query = query.Where(x => x.CreatedAt >= fromAt);
        }
        if (filter.To is not null)
        {
            var toAt = new DateTimeOffset(filter.To.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), PeruOffset);
            query = query.Where(x => x.CreatedAt < toAt);
        }
        if (!string.IsNullOrEmpty(filter.Category))
            query = query.Where(x => x.Category == filter.Category);

        var search = filter.Search?.Trim().ToLower();
        if (!string.IsNullOrEmpty(search))
            query = query.Where(x => (x.UserName != null && x.UserName.ToLower().Contains(search)) ||
                                     x.Action.ToLower().Contains(search) ||
                                     x.Detail.ToLower().Contains(search));

        var total = await query.CountAsync(cancellationToken);
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        var page = Math.Clamp(filter.Page, 1, pages);

        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(x => new AuditLogDto(x.Id, x.CreatedAt, x.UserName, x.UserRole, x.Category, x.Action, x.Detail))
            .ToListAsync(cancellationToken);

        return Ok(new AuditPageDto(items, total, page, PageSize));
    }
}
