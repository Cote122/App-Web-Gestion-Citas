using GestionCitas.Api.Common;
using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GestionCitas.Api.Controllers;

/// <summary>
/// HU-31: lista y exportación de pacientes para el Administrador.
/// Solo datos operativos: no incluye contraseñas ni información clínica.
/// </summary>
[ApiController]
[Route("api/admin/patients")]
[Authorize(Roles = "Administrador")]
public class AdminPatientsController(AppDbContext db) : ControllerBase
{
    private const string PatientRole = "Paciente";
    private static readonly TimeSpan PeruOffset = TimeSpan.FromHours(-5);

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] AdminPatientFilter filter, CancellationToken cancellationToken)
    {
        var (patients, error) = await FindAsync(filter, cancellationToken);
        return error is null ? Ok(patients) : BadRequest(new { message = error });
    }

    // Descarga un Excel con los mismos pacientes que muestra la lista filtrada.
    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] AdminPatientFilter filter, CancellationToken cancellationToken)
    {
        var (patients, error) = await FindAsync(filter, cancellationToken);
        if (error is not null) return BadRequest(new { message = error });

        string[] headers = ["DNI", "Nombre completo", "Correo", "Celular", "Fecha de registro", "Estado", "Citas registradas"];
        var rows = patients!.Select(p => (IReadOnlyList<string>)
        [
            p.Dni,
            p.FullName,
            p.Email,
            p.Phone ?? string.Empty,
            p.CreatedAt.ToOffset(PeruOffset).ToString("dd/MM/yyyy"),
            p.IsActive ? "Activo" : "Inactivo",
            p.AppointmentCount.ToString()
        ]);

        var file = SimpleXlsxWriter.Create("Pacientes", headers, rows);
        var fileName = $"pacientes-{PeruClock.Now:yyyy-MM-dd}.xlsx";
        return File(file, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    private async Task<(List<AdminPatientDto>? Patients, string? Error)> FindAsync(AdminPatientFilter filter, CancellationToken cancellationToken)
    {
        if (filter.From is not null && filter.To is not null && filter.To < filter.From)
            return (null, "La fecha \"Hasta\" no puede ser anterior a \"Desde\".");
        if (filter.Status is not (null or "" or "active" or "inactive"))
            return (null, "Estado no válido.");
        if ((filter.Search?.Length ?? 0) > 100)
            return (null, "La búsqueda no puede superar los 100 caracteres.");

        var query = db.Users.AsNoTracking().Where(u => u.Role == PatientRole);

        var search = filter.Search?.Trim().ToLower();
        if (!string.IsNullOrEmpty(search))
            query = query.Where(u => u.FullName.ToLower().Contains(search) || u.Dni.Contains(search) || u.Email.ToLower().Contains(search));

        if (filter.Status == "active") query = query.Where(u => u.IsActive);
        if (filter.Status == "inactive") query = query.Where(u => !u.IsActive);

        if (filter.From is not null)
        {
            var fromAt = new DateTimeOffset(filter.From.Value.ToDateTime(TimeOnly.MinValue), PeruOffset);
            query = query.Where(u => u.CreatedAt >= fromAt);
        }
        if (filter.To is not null)
        {
            var toAt = new DateTimeOffset(filter.To.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), PeruOffset);
            query = query.Where(u => u.CreatedAt < toAt);
        }

        var patients = await query
            .OrderBy(u => u.FullName)
            .Select(u => new AdminPatientDto(
                u.Id, u.Dni, u.FullName, u.Email, u.Phone, u.CreatedAt, u.IsActive,
                db.Appointments.Count(a => a.PatientId == u.Id)))
            .ToListAsync(cancellationToken);

        return (patients, null);
    }
}
