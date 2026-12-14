namespace GestionCitas.Api.Dtos;

public sealed record SaveFollowUpPlanRequest(
    string? Content,
    DateOnly? NextControlDate,
    bool IsVisibleToPatient);

public sealed record ProfessionalFollowUpPlanDto(
    Guid Id,
    Guid MedicalRecordId,
    Guid AppointmentId,
    Guid PatientId,
    Guid ProfessionalId,
    string Content,
    DateOnly? NextControlDate,
    bool IsVisibleToPatient,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record PatientFollowUpPlanDto(
    Guid Id,
    Guid AppointmentId,
    string AppointmentCode,
    string ProfessionalName,
    string SpecialtyName,
    DateTimeOffset AttentionDate,
    string Content,
    DateOnly? NextControlDate,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);
