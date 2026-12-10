namespace GestionCitas.Api.Dtos;

public record CreateAppointmentRequest(Guid SlotId);
public record CancelAppointmentRequest(string? Reason);
public record RescheduleAppointmentRequest(Guid SlotId, string? Reason);
public record CreateWaitlistRequest(Guid SlotId);
public record AttendanceResponseRequest(string Response);
public record ReschedulingDto(int Maximum, int Used, int Remaining, bool CanReschedule, bool HistoryComplete);

public record AppointmentDto(
    Guid Id,
    string Code,
    Guid SpecialtyId,
    string Specialty,
    Guid ProfessionalId,
    string Professional,
    string Office,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    string Status,
    decimal Price,
    string AttendanceStatus,
    DateTimeOffset? AttendanceRequestedAt,
    DateTimeOffset? AttendanceRespondedAt,
    PaymentSummaryDto? Payment = null,
    ReschedulingDto? Rescheduling = null);

public record WaitlistItemDto(
    Guid Id,
    Guid SlotId,
    string Specialty,
    string Professional,
    string Office,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    string Status,
    int Position,
    DateTimeOffset CreatedAt);

public record CommunicationProcessResult(
    int RemindersCreated,
    int AttendanceRequestsCreated);

public record AdminAttendanceDto(
    Guid AppointmentId,
    string Code,
    Guid PatientId,
    string Patient,
    string PatientEmail,
    string Specialty,
    string Professional,
    DateTimeOffset StartAt,
    string AttendanceStatus,
    DateTimeOffset? AttendanceRequestedAt,
    DateTimeOffset? AttendanceRespondedAt);

