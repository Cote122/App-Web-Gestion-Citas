using GestionCitas.Api.Common;
using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCitas.Api.Services;

public enum AppointmentFeedbackError
{
    None,
    AppointmentNotFound,
    AppointmentNotAttended,
    AlreadyExists,
    InvalidRating,
    CommentTooLong
}

public record AppointmentFeedbackCreationResult(
    PatientAppointmentFeedbackDto? Feedback,
    AppointmentFeedbackError Error
);

public class AppointmentFeedbackService(AppDbContext db)
{
    public async Task<AppointmentFeedbackCreationResult> CreateAsync(
        Guid patientId,
        Guid appointmentId,
        CreateAppointmentFeedbackRequest request)
    {
        if (request.Rating < 1 || request.Rating > 5)
        {
            return new(null, AppointmentFeedbackError.InvalidRating);
        }

        if (request.Comment?.Length > 1000)
        {
            return new(null, AppointmentFeedbackError.CommentTooLong);
        }

        // La cita debe pertenecer al paciente autenticado.
        var appointment = await db.Appointments
            .AsNoTracking()
            .Where(x => x.Id == appointmentId && x.PatientId == patientId)
            .Select(x => new
            {
                x.Id,
                x.Status
            })
            .FirstOrDefaultAsync();

        if (appointment is null)
        {
            return new(null, AppointmentFeedbackError.AppointmentNotFound);
        }

        // Solo se pueden valorar citas atendidas.
        if (appointment.Status != AppointmentStatus.Atendida)
        {
            return new(null, AppointmentFeedbackError.AppointmentNotAttended);
        }

        // Evitar valoraciones duplicadas.
        var alreadyRated = await db.AppointmentFeedbacks
            .AnyAsync(x => x.AppointmentId == appointmentId);

        if (alreadyRated)
        {
            return new(null, AppointmentFeedbackError.AlreadyExists);
        }

        var feedback = new AppointmentFeedback
        {
            AppointmentId = appointmentId,
            Rating = request.Rating,
            Comment = string.IsNullOrWhiteSpace(request.Comment)
                ? null
                : request.Comment.Trim(),
            CreatedAt = PeruClock.Now
        };

        db.AppointmentFeedbacks.Add(feedback);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // El índice único también protege contra dos solicitudes
            // simultáneas para la misma cita.
            db.Entry(feedback).State = EntityState.Detached;

            var duplicate = await db.AppointmentFeedbacks
                .AnyAsync(x => x.AppointmentId == appointmentId);

            if (duplicate)
            {
                return new(null, AppointmentFeedbackError.AlreadyExists);
            }

            throw;
        }

        return new(
            new PatientAppointmentFeedbackDto(
                feedback.AppointmentId,
                feedback.Rating,
                feedback.Comment,
                feedback.CreatedAt
            ),
            AppointmentFeedbackError.None
        );
    }

    public async Task<List<PatientAppointmentFeedbackDto>> MineAsync(Guid patientId)
    {
        return await db.AppointmentFeedbacks
            .AsNoTracking()
            .Where(x => x.Appointment.PatientId == patientId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new PatientAppointmentFeedbackDto(
                x.AppointmentId,
                x.Rating,
                x.Comment,
                x.CreatedAt
            ))
            .ToListAsync();
    }

    // Consulta administrativa con filtros compartidos.
    private IQueryable<AppointmentFeedback> ApplyFilters(
        AdminAppointmentFeedbackQuery filter)
    {
        var query = db.AppointmentFeedbacks.AsNoTracking();

        if (filter.From.HasValue)
        {
            var from = PeruStartOfDay(filter.From.Value);
            query = query.Where(x => x.CreatedAt >= from);
        }

        if (filter.To.HasValue)
        {
            // El límite superior es exclusivo para incluir todo el último día.
            var to = PeruStartOfDay(filter.To.Value.AddDays(1));
            query = query.Where(x => x.CreatedAt < to);
        }

        if (filter.Rating.HasValue)
        {
            query = query.Where(x => x.Rating == filter.Rating.Value);
        }

        if (filter.ProfessionalId.HasValue)
        {
            query = query.Where(x =>
                x.Appointment.Slot.ProfessionalId == filter.ProfessionalId.Value);
        }

        if (filter.PatientId.HasValue)
        {
            query = query.Where(x =>
                x.Appointment.PatientId == filter.PatientId.Value);
        }

        return query;
    }

    public async Task<AdminAppointmentFeedbackPageDto> GetAllAsync(
        AdminAppointmentFeedbackQuery filter)
    {
        var query = ApplyFilters(filter);

        var totalItems = await query.CountAsync();

        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var totalPages = (int)Math.Ceiling(totalItems / (double)pageSize);
        var page = Math.Clamp(filter.Page, 1, Math.Max(totalPages, 1));

        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new AdminAppointmentFeedbackItemDto(
                x.Id,
                x.AppointmentId,
                x.Appointment.Code,
                x.Appointment.PatientId,
                x.Appointment.Patient.FullName,
                x.Appointment.Patient.Dni,
                x.Appointment.Slot.ProfessionalId,
                x.Appointment.Slot.Professional.FullName,
                x.Appointment.Slot.Professional.Specialty.Name,
                x.Appointment.Slot.StartAt,
                x.Rating,
                x.Comment,
                x.CreatedAt
            ))
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new AdminAppointmentFeedbackPageDto(
            items,
            page,
            pageSize,
            totalItems,
            totalPages
        );
    }

    public async Task<AdminAppointmentFeedbackSummaryDto> GetSummaryAsync(
        AdminAppointmentFeedbackQuery filter)
    {
        var query = ApplyFilters(filter);

        var total = await query.CountAsync();

        double? average = total == 0
            ? null
            : await query.AverageAsync(x => (double?)x.Rating);

        var grouped = await query
            .GroupBy(x => x.Rating)
            .Select(g => new
            {
                Rating = g.Key,
                Count = g.Count()
            })
            .ToListAsync();

        var distribution = Enumerable.Range(1, 5)
            .Select(rating => new RatingDistributionDto(
                rating,
                grouped.FirstOrDefault(x => x.Rating == rating)?.Count ?? 0
            ))
            .ToList();

        return new AdminAppointmentFeedbackSummaryDto(
            total,
            average.HasValue ? Math.Round(average.Value, 2) : null,
            distribution
        );
    }

    private static DateTimeOffset PeruStartOfDay(DateOnly date)
    {
        return new DateTimeOffset(
            date.ToDateTime(TimeOnly.MinValue),
            TimeSpan.FromHours(-5)
        );
    }
}