using GestionCitas.Api.Common;
using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GestionCitas.Api.Controllers;

/// <summary>
/// HU-30 (estadísticas de citas) y HU-29 (supervisión por especialidad).
/// Solo devuelve totales agrupados: ni pacientes ni contenido clínico.
/// </summary>
[ApiController]
[Route("api/admin/statistics")]
[Authorize(Roles = "Administrador")]
public class AdminStatisticsController(AppDbContext db) : ControllerBase
{
    private static readonly TimeSpan PeruOffset = TimeSpan.FromHours(-5);
    private const int MaxDays = 366;

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? specialtyId, CancellationToken cancellationToken)
    {
        // Por defecto: el mes actual (hora de Perú).
        var today = DateOnly.FromDateTime(PeruClock.Now.DateTime);
        var start = from ?? new DateOnly(today.Year, today.Month, 1);
        var end = to ?? start.AddMonths(1).AddDays(-1);

        if (end < start)
            return BadRequest(new { message = "La fecha \"Hasta\" no puede ser anterior a \"Desde\"." });
        if (end.DayNumber - start.DayNumber + 1 > MaxDays)
            return BadRequest(new { message = "El periodo no puede superar un año." });
        if (specialtyId is not null && !await db.Specialties.AnyAsync(x => x.Id == specialtyId, cancellationToken))
            return BadRequest(new { message = "Selecciona una especialidad válida." });

        // Se cuenta por la fecha de la cita (no por cuándo se reservó), en hora de Perú.
        var startAt = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), PeruOffset);
        var endAt = new DateTimeOffset(end.AddDays(1).ToDateTime(TimeOnly.MinValue), PeruOffset);

        var query = db.Appointments.AsNoTracking()
            .Where(a => a.Slot.StartAt >= startAt && a.Slot.StartAt < endAt);
        if (specialtyId is not null)
            query = query.Where(a => a.Slot.Professional.SpecialtyId == specialtyId);

        var counts = await query
            .GroupBy(a => new { a.Slot.Professional.SpecialtyId, a.Status })
            .Select(g => new { g.Key.SpecialtyId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);

        // Todas las especialidades activas (o la elegida) aparecen, aunque no tengan citas en el periodo.
        // Una especialidad ya inactiva aparece solo si tuvo citas.
        var withAppointments = counts.Select(c => c.SpecialtyId).Distinct().ToList();
        var specialties = await db.Specialties.AsNoTracking()
            .Where(s => specialtyId == null ? s.IsActive || withAppointments.Contains(s.Id) : s.Id == specialtyId)
            .OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Name })
            .ToListAsync(cancellationToken);

        var bySpecialty = specialties
            .Select(s => new SpecialtyTotalsDto(s.Id, s.Name, Totals(counts.Where(c => c.SpecialtyId == s.Id).Select(c => (c.Status, c.Count)))))
            .ToList();

        return Ok(new AppointmentStatisticsDto(start, end, Totals(counts.Select(c => (c.Status, c.Count))), bySpecialty));
    }

    private static StatusTotalsDto Totals(IEnumerable<(AppointmentStatus Status, int Count)> rows)
    {
        var list = rows.ToList();
        int Of(AppointmentStatus status) => list.Where(x => x.Status == status).Sum(x => x.Count);
        return new StatusTotalsDto(
            list.Sum(x => x.Count),
            Of(AppointmentStatus.Confirmada),
            Of(AppointmentStatus.Atendida),
            Of(AppointmentStatus.Cancelada),
            Of(AppointmentStatus.Reprogramada));
    }
}
