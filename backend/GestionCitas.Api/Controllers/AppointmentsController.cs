using System.Security.Claims;
using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/appointments")]
[Authorize(Roles = "Paciente")]
public class AppointmentsController(AppointmentService appointmentService, AppDbContext db) : ControllerBase
{
    [HttpGet("mine")]
    public async Task<IActionResult> Mine() => Ok(await appointmentService.MineAsync(CurrentUserId()));

    [HttpPost]
    public async Task<IActionResult> Create(CreateAppointmentRequest request)
    {
        var (appointment, error) = await appointmentService.CreateAsync(CurrentUserId(), request.SlotId);
        if (appointment is null) return Conflict(new { message = error });

        await this.AuditAsync(AuditCategories.Appointments, "Reserva de cita", Describe(appointment));
        return Ok(appointment);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Cancel(Guid id)
    {
        // HU-33: se toma el resumen antes de cancelar, para dejarlo en la bitácora.
        var patientId = CurrentUserId();
        var current = await db.Appointments.AsNoTracking()
            .Where(x => x.Id == id && x.PatientId == patientId)
            .Select(x => new { x.Code, Specialty = x.Slot.Professional.Specialty.Name, Professional = x.Slot.Professional.FullName, x.Slot.StartAt })
            .FirstOrDefaultAsync();
        var (ok, error) = await appointmentService.CancelAsync(CurrentUserId(), id);
        if (!ok) return BadRequest(new { message = error });

        await this.AuditAsync(AuditCategories.Appointments, "Cancelación de cita", current is null
            ? $"Cita {id}."
            : $"{current.Code} · {current.Specialty} con {current.Professional} · {current.StartAt.ToOffset(TimeSpan.FromHours(-5)):dd/MM/yyyy HH:mm}.");
        return NoContent();
    }

    [HttpPut("{id:guid}/reschedule")]
    public async Task<IActionResult> Reschedule(Guid id, RescheduleAppointmentRequest request)
    {
        var (appointment, error) = await appointmentService.RescheduleAsync(CurrentUserId(), id, request.SlotId);
        if (appointment is null) return Conflict(new { message = error });

        await this.AuditAsync(AuditCategories.Appointments, "Reprogramación de cita", "Nuevo horario: " + Describe(appointment));
        return Ok(appointment);
    }

    [HttpPut("{id:guid}/attendance")]
    public async Task<IActionResult> RespondAttendance(Guid id, AttendanceResponseRequest request)
    {
        var (appointment, error) = await appointmentService.RespondAttendanceAsync(
            CurrentUserId(),
            id,
            request.Response);

        return appointment is null
            ? BadRequest(new { message = error })
            : Ok(appointment);
    }

    // HU-33: resumen de la cita para la bitácora (hora de Perú).
    private static string Describe(AppointmentDto a) =>
        $"{a.Code} · {a.Specialty} con {a.Professional} · {a.StartAt.ToOffset(TimeSpan.FromHours(-5)):dd/MM/yyyy HH:mm}.";

    private Guid CurrentUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
