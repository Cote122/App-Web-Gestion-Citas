using System.ComponentModel.DataAnnotations;

namespace GestionCitas.Api.Dtos;

public class CreateAppointmentFeedbackRequest
{
    [Range(1, 5)]
    public int Rating { get; set; }

    [MaxLength(1000)]
    public string? Comment { get; set; }
}

public record PatientAppointmentFeedbackDto(
    Guid AppointmentId,
    int Rating,
    string? Comment,
    DateTimeOffset CreatedAt
);

public class AdminAppointmentFeedbackQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }

    public int? Rating { get; set; }
    public Guid? ProfessionalId { get; set; }
    public Guid? PatientId { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public record AdminAppointmentFeedbackItemDto(
    Guid Id,
    Guid AppointmentId,
    string AppointmentCode,
    Guid PatientId,
    string PatientName,
    string PatientDni,
    Guid ProfessionalId,
    string ProfessionalName,
    string SpecialtyName,
    DateTimeOffset AppointmentStartAt,
    int Rating,
    string? Comment,
    DateTimeOffset CreatedAt
);

public record AdminAppointmentFeedbackPageDto(
    List<AdminAppointmentFeedbackItemDto> Items,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages
);

public record RatingDistributionDto(
    int Rating,
    int Count
);

public record AdminAppointmentFeedbackSummaryDto(
    int TotalFeedbacks,
    double? AverageRating,
    List<RatingDistributionDto> Distribution
);