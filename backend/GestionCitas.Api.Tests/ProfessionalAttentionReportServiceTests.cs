using GestionCitas.Api.Data;
using GestionCitas.Api.Models;
using GestionCitas.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GestionCitas.Api.Tests;

public class ProfessionalAttentionReportServiceTests
{
    private static DateTimeOffset Lima(
        int year, int month, int day, int hour = 0, int minute = 0)
    {
        return new DateTimeOffset(
            year, month, day, hour, minute, 0,
            TimeSpan.FromHours(-5));
    }

    [Fact]
    public async Task GetPageAsync_ReturnsOnlyAttendedRecordsForAuthenticatedProfessional()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;

        var professional = await CreateProfessionalAsync(db);
        var anotherProfessional = await CreateProfessionalAsync(db, "02");

        var patient1 = await CreatePatientAsync(db, "01");
        var patient2 = await CreatePatientAsync(db, "02");

        await AddAttentionAsync(
            db, professional, patient1,
            "CITA-001", AppointmentStatus.Atendida,
            Lima(2026, 5, 1), "Consulta general", "Diagnóstico 1");

        await AddAttentionAsync(
            db, professional, patient2,
            "CITA-002", AppointmentStatus.Atendida,
            Lima(2026, 5, 3, 23, 59), "Control médico", "Diagnóstico 2");

        // Fuera del periodo: día anterior.
        await AddAttentionAsync(
            db, professional, patient1,
            "CITA-003", AppointmentStatus.Atendida,
            Lima(2026, 4, 30, 23, 59));

        // Fuera del periodo: límite exclusivo del día siguiente.
        await AddAttentionAsync(
            db, professional, patient1,
            "CITA-004", AppointmentStatus.Atendida,
            Lima(2026, 5, 4));

        // No debe incluir citas que no estén atendidas.
        await AddAttentionAsync(
            db, professional, patient1,
            "CITA-005", AppointmentStatus.Cancelada,
            Lima(2026, 5, 2));

        // Tampoco debe mostrar atenciones de otro profesional.
        await AddAttentionAsync(
            db, anotherProfessional, patient1,
            "CITA-006", AppointmentStatus.Atendida,
            Lima(2026, 5, 2));

        var service = new ProfessionalAttentionReportService(db);

        var result = await service.GetPageAsync(
            professional.UserId!.Value,
            new DateOnly(2026, 5, 1),
            new DateOnly(2026, 5, 3),
            1,
            10);

        Assert.NotNull(result);
        Assert.Equal(2, result.TotalRecords);
        Assert.Equal(1, result.Page);
        Assert.Equal(10, result.PageSize);

        Assert.Equal("CITA-002", result.Items[0].AppointmentCode);
        Assert.Equal("CITA-001", result.Items[1].AppointmentCode);

        Assert.Equal(patient2.FullName, result.Items[0].PatientName);
        Assert.Equal(patient2.Dni, result.Items[0].PatientDni);

        Assert.Equal("Medicina General", result.SpecialtyName);
        Assert.Equal("Medicina General", result.Items[0].Specialty);
        Assert.Equal("Consultorio 1", result.Items[0].Office);
    }

    [Fact]
    public async Task GetPageAsync_CalculatesSummaryAndAppliesPagination()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;

        var professional = await CreateProfessionalAsync(db);

        var patient1 = await CreatePatientAsync(db, "11");
        var patient2 = await CreatePatientAsync(db, "12");

        await AddAttentionAsync(
            db, professional, patient1,
            "CITA-001", AppointmentStatus.Atendida,
            Lima(2026, 5, 1));

        await AddAttentionAsync(
            db, professional, patient2,
            "CITA-002", AppointmentStatus.Atendida,
            Lima(2026, 5, 2));

        await AddAttentionAsync(
            db, professional, patient1,
            "CITA-003", AppointmentStatus.Atendida,
            Lima(2026, 5, 3));

        var service = new ProfessionalAttentionReportService(db);

        var firstPage = await service.GetPageAsync(
            professional.UserId!.Value,
            new DateOnly(2026, 5, 1),
            new DateOnly(2026, 5, 3),
            1,
            2);

        Assert.NotNull(firstPage);

        Assert.Equal(3, firstPage.TotalRecords);
        Assert.Equal(2, firstPage.TotalPages);
        Assert.Equal(2, firstPage.Items.Count);

        Assert.Equal("CITA-003", firstPage.Items[0].AppointmentCode);
        Assert.Equal("CITA-002", firstPage.Items[1].AppointmentCode);

        Assert.Equal(3, firstPage.Summary.TotalAttentions);
        Assert.Equal(2, firstPage.Summary.UniquePatients);
        Assert.Equal(1.00m, firstPage.Summary.AveragePerDay);

        var secondPage = await service.GetPageAsync(
            professional.UserId.Value,
            new DateOnly(2026, 5, 1),
            new DateOnly(2026, 5, 3),
            2,
            2);

        Assert.NotNull(secondPage);
        Assert.Single(secondPage.Items);
        Assert.Equal("CITA-001", secondPage.Items[0].AppointmentCode);
    }

    [Fact]
    public async Task GetPageAsync_ReturnsNullWhenProfessionalDoesNotExistOrIsInactive()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;

        var inactiveProfessional = await CreateProfessionalAsync(
            db, "inactive", isActive: false);

        var service = new ProfessionalAttentionReportService(db);

        var inactiveResult = await service.GetPageAsync(
            inactiveProfessional.UserId!.Value,
            new DateOnly(2026, 5, 1),
            new DateOnly(2026, 5, 31),
            1,
            10);

        var nonexistentResult = await service.GetPageAsync(
            Guid.NewGuid(),
            new DateOnly(2026, 5, 1),
            new DateOnly(2026, 5, 31),
            1,
            10);

        Assert.Null(inactiveResult);
        Assert.Null(nonexistentResult);
    }

    [Fact]
    public async Task GetAllForExportAsync_ReturnsEveryRecordInSelectedPeriod()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;

        var professional = await CreateProfessionalAsync(db);

        var patient1 = await CreatePatientAsync(db, "21");
        var patient2 = await CreatePatientAsync(db, "22");

        await AddAttentionAsync(
            db, professional, patient1,
            "CITA-001", AppointmentStatus.Atendida,
            Lima(2026, 5, 1));

        await AddAttentionAsync(
            db, professional, patient2,
            "CITA-002", AppointmentStatus.Atendida,
            Lima(2026, 5, 2));

        await AddAttentionAsync(
            db, professional, patient1,
            "CITA-003", AppointmentStatus.Atendida,
            Lima(2026, 5, 3));

        var service = new ProfessionalAttentionReportService(db);

        var result = await service.GetAllForExportAsync(
            professional.UserId!.Value,
            new DateOnly(2026, 5, 1),
            new DateOnly(2026, 5, 3));

        Assert.NotNull(result);

        Assert.Equal(3, result.Items.Count);
        Assert.Equal(3, result.Summary.TotalAttentions);
        Assert.Equal(2, result.Summary.UniquePatients);

        Assert.Equal("CITA-003", result.Items[0].AppointmentCode);
        Assert.Equal("CITA-002", result.Items[1].AppointmentCode);
        Assert.Equal("CITA-001", result.Items[2].AppointmentCode);
    }

    private static async Task<Professional> CreateProfessionalAsync(
        AppDbContext db,
        string suffix = "01",
        bool isActive = true)
    {
        var user = new User
        {
            Dni = $"700000{suffix}",
            Email = $"professional{suffix}@test.local",
            FullName = $"Usuario Profesional {suffix}",
            PasswordHash = "test-hash",
            Role = "Profesional"
        };

        var specialty = new Specialty
        {
            Name = "Medicina General",
            Description = "Especialidad para pruebas",
            Price = 50m
        };

        var professional = new Professional
        {
            User = user,
            UserId = user.Id,
            Specialty = specialty,
            SpecialtyId = specialty.Id,
            FullName = $"Profesional {suffix}",
            Office = "Consultorio 1",
            IsActive = isActive
        };

        db.Professionals.Add(professional);
        await db.SaveChangesAsync();

        return professional;
    }

    private static async Task<User> CreatePatientAsync(
        AppDbContext db,
        string suffix)
    {
        var patient = new User
        {
            Dni = $"400000{suffix}",
            Email = $"patient{suffix}@test.local",
            FullName = $"Paciente {suffix}",
            PasswordHash = "test-hash",
            Role = "Paciente"
        };

        db.Users.Add(patient);
        await db.SaveChangesAsync();

        return patient;
    }

    private static async Task AddAttentionAsync(
        AppDbContext db,
        Professional professional,
        User patient,
        string appointmentCode,
        AppointmentStatus status,
        DateTimeOffset attentionDate,
        string? reason = null,
        string? diagnosis = null)
    {
        var slot = new AvailabilitySlot
        {
            ProfessionalId = professional.Id,
            Professional = professional,
            StartAt = attentionDate.AddHours(-1),
            EndAt = attentionDate.AddMinutes(-30),
            IsAvailable = false,
            IsEnabled = true,
            RowVersion = [1]
        };

        var appointment = new Appointment
        {
            Code = appointmentCode,
            PatientId = patient.Id,
            Patient = patient,
            SlotId = slot.Id,
            Slot = slot,
            Status = status,
            Reason = reason
        };

        var medicalRecord = new MedicalRecord
        {
            PatientId = patient.Id,
            Patient = patient,
            ProfessionalId = professional.Id,
            Professional = professional,
            AppointmentId = appointment.Id,
            Appointment = appointment,
            AttentionDate = attentionDate,
            Diagnosis = diagnosis
        };

        db.MedicalRecords.Add(medicalRecord);
        await db.SaveChangesAsync();
    }

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection connection;

        public AppDbContext Context { get; }

        private TestDatabase(
            SqliteConnection connection,
            AppDbContext context)
        {
            this.connection = connection;
            Context = context;
        }

        public static async Task<TestDatabase> CreateAsync()
        {
            SQLitePCL.Batteries_V2.Init();

            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(connection)
                .Options;

            var context = new SqliteTestDbContext(options);

            await context.Database.EnsureCreatedAsync();

            return new TestDatabase(connection, context);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class SqliteTestDbContext(
        DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<MedicalRecord>()
                .Property(x => x.AttentionDate)
                .HasConversion<long>(
                    value => value.UtcDateTime.Ticks,
                    ticks => new DateTimeOffset(ticks, TimeSpan.Zero));

            modelBuilder.Entity<AvailabilitySlot>()
                .Property(x => x.RowVersion)
                .ValueGeneratedNever()
                .IsConcurrencyToken(false);
        }
    }
}
