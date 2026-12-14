using GestionCitas.Api.Common;
using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCitas.Api.Services;

public enum FollowUpPlanError
{
    None,
    AppointmentNotFound,
    InvalidAttention,
    ContentRequired,
    ContentTooLong,
    InvalidControlDate
}

public sealed record FollowUpPlanResult(
    ProfessionalFollowUpPlanDto? Plan,
    FollowUpPlanError Error);

public sealed class FollowUpPlanService(AppDbContext db)
{
    private static readonly TimeSpan PeruOffset = TimeSpan.FromHours(-5);

    public async Task<FollowUpPlanResult> GetForProfessionalAsync(
        Guid authenticatedUserId,
        Guid appointmentId,
        CancellationToken cancellationToken = default)
    {
        var attention = await FindValidAttentionAsync(
            authenticatedUserId,
            appointmentId,
            cancellationToken);

        if (attention.Error != FollowUpPlanError.None)
            return new(null, attention.Error);

        var plan = await db.FollowUpPlans
            .AsNoTracking()
            .Where(x => x.MedicalRecordId == attention.MedicalRecordId)
            .Select(x => new ProfessionalFollowUpPlanDto(
                x.Id,
                x.MedicalRecordId,
                x.AppointmentId,
                x.PatientId,
                x.ProfessionalId,
                x.Content,
                x.NextControlDate,
                x.IsVisibleToPatient,
                x.CreatedAt,
                x.UpdatedAt))
            .SingleOrDefaultAsync(cancellationToken);

        return new(plan, FollowUpPlanError.None);
    }

    public async Task<FollowUpPlanResult> SaveAsync(
        Guid authenticatedUserId,
        Guid appointmentId,
        SaveFollowUpPlanRequest request,
        CancellationToken cancellationToken = default)
    {
        var content = request.Content?.Trim() ?? string.Empty;
        if (content.Length == 0)
            return new(null, FollowUpPlanError.ContentRequired);

        if (content.Length > 2000)
            return new(null, FollowUpPlanError.ContentTooLong);

        var attention = await FindValidAttentionAsync(
            authenticatedUserId,
            appointmentId,
            cancellationToken);

        if (attention.Error != FollowUpPlanError.None)
            return new(null, attention.Error);

        var attentionDate = DateOnly.FromDateTime(
            attention.AttentionDate.ToOffset(PeruOffset).DateTime);

        if (request.NextControlDate.HasValue &&
            request.NextControlDate.Value < attentionDate)
        {
            return new(null, FollowUpPlanError.InvalidControlDate);
        }

        var plan = await db.FollowUpPlans
            .SingleOrDefaultAsync(
                x => x.MedicalRecordId == attention.MedicalRecordId,
                cancellationToken);

        if (plan is null)
        {
            plan = new FollowUpPlan
            {
                MedicalRecordId = attention.MedicalRecordId,
                AppointmentId = attention.AppointmentId,
                PatientId = attention.PatientId,
                ProfessionalId = attention.ProfessionalId,
                CreatedAt = PeruClock.Now
            };
            db.FollowUpPlans.Add(plan);
        }
        else
        {
            // Los identificadores siempre se derivan de la atención validada.
            plan.AppointmentId = attention.AppointmentId;
            plan.PatientId = attention.PatientId;
            plan.ProfessionalId = attention.ProfessionalId;
            plan.UpdatedAt = PeruClock.Now;
        }

        plan.Content = content;
        plan.NextControlDate = request.NextControlDate;
        plan.IsVisibleToPatient = request.IsVisibleToPatient;

        await db.SaveChangesAsync(cancellationToken);

        return new(ToProfessionalDto(plan), FollowUpPlanError.None);
    }

    public Task<List<PatientFollowUpPlanDto>> GetVisibleForPatientAsync(
        Guid patientId,
        CancellationToken cancellationToken = default)
    {
        return db.FollowUpPlans
            .AsNoTracking()
            .Where(x => x.PatientId == patientId && x.IsVisibleToPatient)
            .OrderByDescending(x => x.MedicalRecord.AttentionDate)
            .Select(x => new PatientFollowUpPlanDto(
                x.Id,
                x.AppointmentId,
                x.Appointment.Code,
                x.Professional.FullName,
                x.Professional.Specialty.Name,
                x.MedicalRecord.AttentionDate,
                x.Content,
                x.NextControlDate,
                x.CreatedAt,
                x.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    private async Task<AttentionValidation> FindValidAttentionAsync(
        Guid authenticatedUserId,
        Guid appointmentId,
        CancellationToken cancellationToken)
    {
        var appointment = await db.Appointments
            .AsNoTracking()
            .Where(x =>
                x.Id == appointmentId &&
                x.Slot.Professional.UserId == authenticatedUserId)
            .Select(x => new
            {
                x.Id,
                x.PatientId,
                x.Status,
                ProfessionalId = x.Slot.ProfessionalId
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (appointment is null)
            return AttentionValidation.Failed(FollowUpPlanError.AppointmentNotFound);

        if (appointment.Status != AppointmentStatus.Atendida)
            return AttentionValidation.Failed(FollowUpPlanError.InvalidAttention);

        var record = await db.MedicalRecords
            .AsNoTracking()
            .Where(x => x.AppointmentId == appointment.Id)
            .Select(x => new
            {
                x.Id,
                x.PatientId,
                x.ProfessionalId,
                x.AttentionDate
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (record is null ||
            record.PatientId != appointment.PatientId ||
            record.ProfessionalId != appointment.ProfessionalId)
        {
            return AttentionValidation.Failed(FollowUpPlanError.InvalidAttention);
        }

        return new AttentionValidation(
            FollowUpPlanError.None,
            record.Id,
            appointment.Id,
            appointment.PatientId,
            appointment.ProfessionalId,
            record.AttentionDate);
    }

    private static ProfessionalFollowUpPlanDto ToProfessionalDto(FollowUpPlan plan) =>
        new(
            plan.Id,
            plan.MedicalRecordId,
            plan.AppointmentId,
            plan.PatientId,
            plan.ProfessionalId,
            plan.Content,
            plan.NextControlDate,
            plan.IsVisibleToPatient,
            plan.CreatedAt,
            plan.UpdatedAt);

    private sealed record AttentionValidation(
        FollowUpPlanError Error,
        Guid MedicalRecordId,
        Guid AppointmentId,
        Guid PatientId,
        Guid ProfessionalId,
        DateTimeOffset AttentionDate)
    {
        public static AttentionValidation Failed(FollowUpPlanError error) =>
            new(error, Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty, default);
    }
}
