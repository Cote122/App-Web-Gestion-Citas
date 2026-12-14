using System.ComponentModel.DataAnnotations;
using GestionCitas.Api.Common;

namespace GestionCitas.Api.Models;

public class FollowUpPlan
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid MedicalRecordId { get; set; }
    public MedicalRecord MedicalRecord { get; set; } = null!;

    public Guid AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;

    public Guid PatientId { get; set; }
    public User Patient { get; set; } = null!;

    public Guid ProfessionalId { get; set; }
    public Professional Professional { get; set; } = null!;

    [Required, MaxLength(2000)]
    public string Content { get; set; } = string.Empty;

    public DateOnly? NextControlDate { get; set; }
    public bool IsVisibleToPatient { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = PeruClock.Now;
    public DateTimeOffset? UpdatedAt { get; set; }
}
