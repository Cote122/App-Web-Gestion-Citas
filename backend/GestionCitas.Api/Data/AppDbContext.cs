using GestionCitas.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCitas.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Specialty> Specialties => Set<Specialty>();
    public DbSet<Professional> Professionals => Set<Professional>();
    public DbSet<AvailabilitySlot> AvailabilitySlots => Set<AvailabilitySlot>();
    public DbSet<ProfessionalWeeklySlot> ProfessionalWeeklySlots => Set<ProfessionalWeeklySlot>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<AppointmentAuditLog> AppointmentAuditLogs => Set<AppointmentAuditLog>();
    public DbSet<WaitlistEntry> WaitlistEntries => Set<WaitlistEntry>();
    public DbSet<MedicalRecord> MedicalRecords => Set<MedicalRecord>();
    public DbSet<MedicalDocument> MedicalDocuments => Set<MedicalDocument>();
    public DbSet<ClinicalResult> ClinicalResults => Set<ClinicalResult>();
    public DbSet<ClinicalResultFile> ClinicalResultFiles => Set<ClinicalResultFile>();
    public DbSet<ClinicalEncounter> ClinicalEncounters => Set<ClinicalEncounter>();
    public DbSet<Prescription> Prescriptions => Set<Prescription>();
    public DbSet<PrescriptionItem> PrescriptionItems => Set<PrescriptionItem>();
    public DbSet<PrescriptionCorrection> PrescriptionCorrections => Set<PrescriptionCorrection>();
    public DbSet<NotificationOutbox> NotificationOutbox => Set<NotificationOutbox>();
    public DbSet<ProfessionalAbsence> ProfessionalAbsences => Set<ProfessionalAbsence>();
    public DbSet<AppointmentChangeRequest> AppointmentChangeRequests => Set<AppointmentChangeRequest>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAttempt> PaymentAttempts => Set<PaymentAttempt>();
    public DbSet<PaymentRefund> PaymentRefunds => Set<PaymentRefund>();
    public DbSet<AppointmentFeedback> AppointmentFeedbacks => Set<AppointmentFeedback>();
    public DbSet<FollowUpPlan> FollowUpPlans => Set<FollowUpPlan>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // HU-33: la bitácora se consulta por fecha (lo más reciente primero).
        modelBuilder.Entity<AuditLog>().HasIndex(x => x.CreatedAt);

        modelBuilder.Entity<PrescriptionCorrection>(entity =>
        {
            entity.HasOne<Prescription>().WithMany().HasForeignKey(x => x.PrescriptionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Administrator).WithMany().HasForeignKey(x => x.CorrectedBy).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.PrescriptionId, x.CorrectedAt });
        });
        modelBuilder.Entity<Prescription>(entity =>
        {
            entity.HasOne(x => x.Encounter).WithMany().HasForeignKey(x => x.EncounterId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Professional).WithMany().HasForeignKey(x => x.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.PrescriptionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.PatientId, x.IssuedAt });
            entity.Property(x => x.IsActive).IsConcurrencyToken();
        });
        modelBuilder.Entity<PrescriptionItem>().HasIndex(x => new { x.PrescriptionId, x.SortOrder });

        modelBuilder.Entity<ClinicalResult>(entity =>
        {
            entity.HasIndex(x => new { x.PatientId, x.PublishedAt });
            entity.HasIndex(x => x.AppointmentId);
            entity.HasMany(x => x.Files).WithOne().HasForeignKey(x => x.ClinicalResultId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(x => x.Status).IsConcurrencyToken();
            entity.Property(x => x.IsVisibleToPatient).IsConcurrencyToken();
            entity.Property(x => x.PublishedAt).IsConcurrencyToken();
            entity.Property(x => x.Summary).IsConcurrencyToken();
        });

        modelBuilder.Entity<MedicalDocument>(entity =>
        {
            entity.HasIndex(x => new { x.AppointmentId, x.CreatedAt });
            entity.HasIndex(x => new { x.PatientId, x.CreatedAt });
            entity.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Appointment).WithMany().HasForeignKey(x => x.AppointmentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.UploadedByUser).WithMany().HasForeignKey(x => x.UploadedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(x => x.Dni).IsUnique();
            entity.HasIndex(x => x.Email).IsUnique();
        });

        modelBuilder.Entity<Specialty>()
            .Property(x => x.Price)
            .HasPrecision(10, 2);

        modelBuilder.Entity<Professional>()
            .HasOne(x => x.User)
            .WithOne()
            .HasForeignKey<Professional>(x => x.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<AvailabilitySlot>()
            .HasIndex(x => new { x.ProfessionalId, x.StartAt })
            .IsUnique();

        modelBuilder.Entity<ProfessionalWeeklySlot>(entity =>
        {
            entity.HasOne(x => x.Professional).WithMany(x => x.WeeklySlots)
                .HasForeignKey(x => x.ProfessionalId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(x => new { x.ProfessionalId, x.DayOfWeek, x.StartTime }).IsUnique();
            entity.Property(x => x.StartTime).HasColumnType("time(0)");
        });

        // HU-14: vacaciones y licencias del profesional.
        modelBuilder.Entity<ProfessionalAbsence>(entity =>
        {
            entity.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(x => new { x.ProfessionalId, x.StartAt, x.EndAt });
        });

        modelBuilder.Entity<MedicalRecord>(entity =>
        {
            entity.HasOne(x => x.Patient)
                .WithMany()
                .HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Professional)
                .WithMany()
                .HasForeignKey(x => x.ProfessionalId)
                .OnDelete(DeleteBehavior.Restrict);
        }); // <-- Llave faltante agregada aquí

        modelBuilder.Entity<Appointment>(entity =>
        {
            entity.Property(x => x.Status).HasConversion<string>();
            entity.Property(x => x.AttendanceStatus).HasConversion<string>();
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.Property(x => x.Amount).HasPrecision(10, 2);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(x => x.AppointmentId).IsUnique();
            entity.HasIndex(x => x.ReceiptNumber).IsUnique().HasFilter("[ReceiptNumber] IS NOT NULL");
            entity.HasOne(x => x.Appointment).WithOne(x => x.Payment)
                .HasForeignKey<Payment>(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.RegisteredByCashier).WithMany()
                .HasForeignKey(x => x.RegisteredByCashierId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PaymentAttempt>(entity =>
        {
            entity.Property(x => x.ChargedAmount).HasPrecision(10, 2);
            entity.Property(x => x.ExchangeRate).HasPrecision(12, 6);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(x => x.ProviderOrderId).IsUnique();
            entity.HasIndex(x => new { x.PaymentId, x.AttemptNumber }).IsUnique();
            entity.HasOne(x => x.Payment).WithMany(x => x.Attempts)
                .HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PaymentRefund>(entity =>
        {
            entity.Property(x => x.Amount).HasPrecision(10, 2);
            entity.Property(x => x.ProviderAmount).HasPrecision(10, 2);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(x => x.PaymentId).IsUnique();
            entity.HasIndex(x => x.RefundNumber).IsUnique();
            entity.HasIndex(x => x.ProviderRefundId).IsUnique().HasFilter("[ProviderRefundId] IS NOT NULL");
            entity.HasOne(x => x.Payment).WithOne(x => x.Refund)
                .HasForeignKey<PaymentRefund>(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.RequestedByCashier).WithMany()
                .HasForeignKey(x => x.RequestedByCashierId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AppointmentAuditLog>(entity =>
        {
            entity.HasIndex(x => new { x.AppointmentId, x.CreatedAt });

            entity.HasOne(x => x.Appointment)
                .WithMany()
                .HasForeignKey(x => x.AppointmentId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => x.AppointmentId);
        });

        modelBuilder.Entity<WaitlistEntry>(entity =>
        {
            entity.Property(x => x.Status).HasConversion<string>();

            entity.HasIndex(x => new { x.SlotId, x.Status, x.CreatedAt });

            entity.HasOne(x => x.Slot)
                .WithMany()
                .HasForeignKey(x => x.SlotId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.AssignedAppointment)
                .WithMany()
                .HasForeignKey(x => x.AssignedAppointmentId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<NotificationOutbox>(entity =>
        {
            entity.HasIndex(x => new { x.Status, x.CreatedAt });

            entity.HasIndex(x => new { x.Type, x.RelatedAppointmentId })
                .IsUnique()
                .HasFilter("[RelatedAppointmentId] IS NOT NULL");

            entity.HasOne<Appointment>()
                .WithMany()
                .HasForeignKey(x => x.RelatedAppointmentId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<AppointmentChangeRequest>(entity =>
        {
            entity.ToTable("AppointmentChangeRequests", table =>
            {
                table.HasCheckConstraint(
                    "CK_AppointmentChangeRequests_Type_TargetSlot",
                    """
                    ([Type] = 'Cancelacion' AND [TargetSlotId] IS NULL)
                    OR
                    ([Type] = 'Reprogramacion' AND [TargetSlotId] IS NOT NULL)
                    """);

                table.HasCheckConstraint(
                    "CK_AppointmentChangeRequests_Status_Review",
                    """
                    (
                        [Status] = 'PendienteAprobacion'
                        AND [ReviewedByAdminId] IS NULL
                        AND [ReviewedAt] IS NULL
                    )
                    OR
                    (
                        [Status] IN ('Aprobada', 'Rechazada')
                        AND [ReviewedByAdminId] IS NOT NULL
                        AND [ReviewedAt] IS NOT NULL
                    )
                    """);
            });

            entity.Property(x => x.Id)
                .HasDefaultValueSql("(NEWID())");

            entity.Property(x => x.Type)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(24)
                .HasDefaultValue(AppointmentChangeRequestStatus.PendienteAprobacion)
                .IsConcurrencyToken();

            entity.Property(x => x.Reason)
                .HasMaxLength(500);

            entity.Property(x => x.AdminComment)
                .HasMaxLength(500);

            entity.Property(x => x.CreatedAt)
                .HasDefaultValueSql(
                    "(TODATETIMEOFFSET(SYSUTCDATETIME(), '-05:00'))");

            // Relaciones
            entity.HasOne(x => x.Appointment)
                .WithMany()
                .HasForeignKey(x => x.AppointmentId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_AppointmentChangeRequests_Appointments");

            entity.HasOne(x => x.RequestedByProfessional)
                .WithMany()
                .HasForeignKey(x => x.RequestedByProfessionalId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_AppointmentChangeRequests_Professionals");

            entity.HasOne(x => x.TargetSlot)
                .WithMany()
                .HasForeignKey(x => x.TargetSlotId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_AppointmentChangeRequests_AvailabilitySlots");

            entity.HasOne(x => x.ReviewedByAdmin)
                .WithMany()
                .HasForeignKey(x => x.ReviewedByAdminId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_AppointmentChangeRequests_ReviewedByAdmin");

            // Índices
            entity.HasIndex(x => new { x.AppointmentId, x.CreatedAt })
                .HasDatabaseName("IX_AppointmentChangeRequests_AppointmentId_CreatedAt");

            entity.HasIndex(x => new { x.Status, x.CreatedAt })
                .HasDatabaseName("IX_AppointmentChangeRequests_Status_CreatedAt");

            entity.HasIndex(x => new { x.RequestedByProfessionalId, x.CreatedAt })
                .HasDatabaseName("IX_AppointmentChangeRequests_Professional_CreatedAt");

            entity.HasIndex(x => x.AppointmentId)
                .IsUnique()
                .HasFilter("[Status] = 'PendienteAprobacion'")
                .HasDatabaseName("UX_AppointmentChangeRequests_OnePendingPerAppointment");

            entity.HasIndex(x => x.TargetSlotId)
                .HasFilter("[TargetSlotId] IS NOT NULL")
                .HasDatabaseName("IX_AppointmentChangeRequests_TargetSlotId");

            entity.HasIndex(x => x.ReviewedByAdminId)
                .HasFilter("[ReviewedByAdminId] IS NOT NULL")
                .HasDatabaseName("IX_AppointmentChangeRequests_ReviewedByAdminId");
        });

        modelBuilder.Entity<AppointmentFeedback>(entity =>
        {
            entity.ToTable("AppointmentFeedbacks", table =>
            {
                table.HasCheckConstraint(
                    "CK_AppointmentFeedbacks_Rating",
                    "[Rating] >= 1 AND [Rating] <= 5");
            });

            entity.Property(x => x.Id)
                .HasDefaultValueSql("(NEWID())");

            entity.Property(x => x.Comment)
                .HasMaxLength(1000);

            entity.Property(x => x.CreatedAt)
                .HasDefaultValueSql(
                    "(TODATETIMEOFFSET(SYSUTCDATETIME(), '-05:00'))");

            entity.HasOne(x => x.Appointment)
                .WithOne()
                .HasForeignKey<AppointmentFeedback>(x => x.AppointmentId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_AppointmentFeedbacks_Appointments");

            entity.HasIndex(x => x.AppointmentId)
                .IsUnique()
                .HasDatabaseName("UX_AppointmentFeedbacks_AppointmentId");
        });

        modelBuilder.Entity<FollowUpPlan>(entity =>
        {
            entity.ToTable("FollowUpPlans");

            entity.Property(x => x.Id)
                .HasDefaultValueSql("(NEWID())");

            entity.Property(x => x.Content)
                .HasMaxLength(2000)
                .IsRequired();

            entity.Property(x => x.NextControlDate)
                .HasColumnType("date");

            entity.Property(x => x.CreatedAt)
                .HasDefaultValueSql("(SWITCHOFFSET(SYSDATETIMEOFFSET(), '-05:00'))");

            entity.HasOne(x => x.MedicalRecord)
                .WithOne()
                .HasForeignKey<FollowUpPlan>(x => x.MedicalRecordId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_FollowUpPlans_MedicalRecords");

            entity.HasOne(x => x.Appointment)
                .WithOne()
                .HasForeignKey<FollowUpPlan>(x => x.AppointmentId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_FollowUpPlans_Appointments");

            entity.HasOne(x => x.Patient)
                .WithMany()
                .HasForeignKey(x => x.PatientId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_FollowUpPlans_Users");

            entity.HasOne(x => x.Professional)
                .WithMany()
                .HasForeignKey(x => x.ProfessionalId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_FollowUpPlans_Professionals");

            entity.HasIndex(x => x.MedicalRecordId)
                .IsUnique()
                .HasDatabaseName("UX_FollowUpPlans_MedicalRecordId");

            entity.HasIndex(x => x.AppointmentId)
                .IsUnique()
                .HasDatabaseName("UX_FollowUpPlans_AppointmentId");

            entity.HasIndex(x => new { x.PatientId, x.IsVisibleToPatient, x.CreatedAt })
                .HasDatabaseName("IX_FollowUpPlans_Patient_Visibility_CreatedAt");
        });
    }
}
