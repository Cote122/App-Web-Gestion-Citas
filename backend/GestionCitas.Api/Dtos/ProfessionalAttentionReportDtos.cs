namespace GestionCitas.Api.Dtos.ProfessionalReports;

public sealed record ProfessionalAttentionReportItemDto(
    Guid Id,
    Guid AppointmentId,
    string AppointmentCode,
    string PatientName,
    string PatientDni,
    string Specialty,
    string Office,
    DateTimeOffset AttentionDate,
    string? Reason,
    string? Diagnosis);

public sealed record ProfessionalAttentionReportSummaryDto(
    int TotalAttentions,
    int UniquePatients,
    decimal AveragePerDay);

public sealed record ProfessionalAttentionReportResponseDto(
    string ProfessionalName,
    string SpecialtyName,
    DateOnly StartDate,
    DateOnly EndDate,
    int Page,
    int PageSize,
    int TotalRecords,
    int TotalPages,
    ProfessionalAttentionReportSummaryDto Summary,
    IReadOnlyList<ProfessionalAttentionReportItemDto> Items);

public sealed record ProfessionalAttentionReportExportDataDto(
    string ProfessionalName,
    string SpecialtyName,
    DateOnly StartDate,
    DateOnly EndDate,
    ProfessionalAttentionReportSummaryDto Summary,
    IReadOnlyList<ProfessionalAttentionReportItemDto> Items);
