using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos.ProfessionalReports;
using GestionCitas.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCitas.Api.Services;

/// <summary>
/// Consulta las atenciones del profesional asociado al usuario autenticado.
/// El UserId procede del JWT; nunca se recibe un ProfessionalId desde el cliente.
/// </summary>
public sealed class ProfessionalAttentionReportService(AppDbContext db)
{
    private static readonly TimeSpan PeruOffset = TimeSpan.FromHours(-5);

    public async Task<ProfessionalAttentionReportResponseDto?> GetPageAsync(
        Guid authenticatedUserId,
        DateOnly startDate,
        DateOnly endDate,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var owner = await FindProfessionalAsync(authenticatedUserId, cancellationToken);
        if (owner is null)
            return null;

        var query = BuildQuery(owner.Id, startDate, endDate);
        var totalRecords = await query.CountAsync(cancellationToken);
        var summary = await BuildSummaryAsync(query, totalRecords, startDate, endDate, cancellationToken);

        var orderedQuery = query
            .OrderByDescending(record => record.AttentionDate)
            .ThenBy(record => record.Appointment.Code);

        var items = await ProjectItems(
                orderedQuery
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize))
            .ToListAsync(cancellationToken);

        var totalPages = totalRecords == 0
            ? 0
            : (int)Math.Ceiling(totalRecords / (double)pageSize);

        return new ProfessionalAttentionReportResponseDto(
            owner.FullName,
            owner.SpecialtyName,
            startDate,
            endDate,
            page,
            pageSize,
            totalRecords,
            totalPages,
            summary,
            items);
    }

    public async Task<ProfessionalAttentionReportExportDataDto?> GetAllForExportAsync(
        Guid authenticatedUserId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken = default)
    {
        var owner = await FindProfessionalAsync(authenticatedUserId, cancellationToken);
        if (owner is null)
            return null;

        var query = BuildQuery(owner.Id, startDate, endDate);
        var totalRecords = await query.CountAsync(cancellationToken);
        var summary = await BuildSummaryAsync(query, totalRecords, startDate, endDate, cancellationToken);

        var orderedQuery = query
            .OrderByDescending(record => record.AttentionDate)
            .ThenBy(record => record.Appointment.Code);

        var items = await ProjectItems(orderedQuery)
            .ToListAsync(cancellationToken);

        return new ProfessionalAttentionReportExportDataDto(
            owner.FullName,
            owner.SpecialtyName,
            startDate,
            endDate,
            summary,
            items);
    }

    private Task<ProfessionalOwner?> FindProfessionalAsync(
        Guid authenticatedUserId,
        CancellationToken cancellationToken)
    {
        return db.Professionals
            .AsNoTracking()
            .Where(x => x.UserId == authenticatedUserId && x.IsActive)
            .Select(x => new ProfessionalOwner(
                x.Id,
                x.FullName,
                x.Specialty.Name))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private static IQueryable<MedicalRecord> BuildQuery(
        AppDbContext context,
        Guid professionalId,
        DateOnly startDate,
        DateOnly endDate)
    {
        var startInclusive = new DateTimeOffset(
            startDate.ToDateTime(TimeOnly.MinValue), PeruOffset);
        var endExclusive = new DateTimeOffset(
            endDate.AddDays(1).ToDateTime(TimeOnly.MinValue), PeruOffset);

        return context.MedicalRecords
            .AsNoTracking()
            .Where(record =>
                record.ProfessionalId == professionalId &&
                record.Appointment.Status == AppointmentStatus.Atendida &&
                record.AttentionDate >= startInclusive &&
                record.AttentionDate < endExclusive);
    }

    // Sobrecarga para mantener el DbContext encapsulado en el servicio.
    private IQueryable<MedicalRecord> BuildQuery(
        Guid professionalId,
        DateOnly startDate,
        DateOnly endDate) => BuildQuery(db, professionalId, startDate, endDate);

    private static IQueryable<ProfessionalAttentionReportItemDto> ProjectItems(
        IQueryable<MedicalRecord> query)
    {
        return query.Select(record => new ProfessionalAttentionReportItemDto(
            record.Id,
            record.AppointmentId,
            record.Appointment.Code,
            record.Patient.FullName,
            record.Patient.Dni,
            record.Professional.Specialty.Name,
            record.Professional.Office,
            record.AttentionDate,
            record.Appointment.Reason,
            record.Diagnosis));
    }

    private static async Task<ProfessionalAttentionReportSummaryDto> BuildSummaryAsync(
        IQueryable<MedicalRecord> query,
        int totalRecords,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken)
    {
        if (totalRecords == 0)
            return new ProfessionalAttentionReportSummaryDto(0, 0, 0m);

        var uniquePatients = await query
            .Select(x => x.PatientId)
            .Distinct()
            .CountAsync(cancellationToken);

        // Promedio sobre todos los días calendario seleccionados, inclusive.
        var selectedDays = endDate.DayNumber - startDate.DayNumber + 1;
        var averagePerDay = Math.Round(
            totalRecords / (decimal)selectedDays,
            2,
            MidpointRounding.AwayFromZero);

        return new ProfessionalAttentionReportSummaryDto(
            totalRecords,
            uniquePatients,
            averagePerDay);
    }

    private sealed record ProfessionalOwner(Guid Id, string FullName, string SpecialtyName);
}
