using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using GestionCitas.Api.Controllers;
using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Models;
using GestionCitas.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace GestionCitas.Api.Tests;

public class AppointmentFeedbackControllerTests
{
    [Fact]
    public async Task Patient_CanRateOwnAttendedAppointment()
    {
        using var app = new TestApplication();
        app.SignIn(app.Data.PatientId, "Paciente");

        using var response = await app.CreateFeedbackAsync(
            app.Data.AppointmentId, 5, "Excelente atención.");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var feedback = await response.Content
            .ReadFromJsonAsync<PatientAppointmentFeedbackDto>();

        Assert.NotNull(feedback);
        Assert.Equal(app.Data.AppointmentId, feedback.AppointmentId);
        Assert.Equal(5, feedback.Rating);
        Assert.Equal("Excelente atención.", feedback.Comment);

        using var scope = app.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(1, await db.AppointmentFeedbacks.CountAsync());
    }

    [Fact]
    public async Task Patient_CannotRateAnotherPatientsAppointment()
    {
        using var app = new TestApplication();
        app.SignIn(app.Data.OtherUserId, "Paciente");

        using var response = await app.CreateFeedbackAsync(
            app.Data.AppointmentId, 4);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        using var scope = app.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Empty(await db.AppointmentFeedbacks.ToListAsync());
    }

    [Fact]
    public async Task Patient_CannotRateAppointmentThatIsNotAttended()
    {
        using var app = new TestApplication(attended: false);
        app.SignIn(app.Data.PatientId, "Paciente");

        using var response = await app.CreateFeedbackAsync(
            app.Data.AppointmentId, 4);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = app.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Empty(await db.AppointmentFeedbacks.ToListAsync());
    }

    [Fact]
    public async Task Patient_CannotRateSameAppointmentTwice()
    {
        using var app = new TestApplication();
        app.SignIn(app.Data.PatientId, "Paciente");

        using var first = await app.CreateFeedbackAsync(
            app.Data.AppointmentId, 5);

        using var second = await app.CreateFeedbackAsync(
            app.Data.AppointmentId, 3);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        using var scope = app.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(1, await db.AppointmentFeedbacks.CountAsync());
        Assert.Equal(5, (await db.AppointmentFeedbacks.SingleAsync()).Rating);
    }

    [Fact]
    public async Task Patient_CannotSubmitRatingOutsideAllowedRange()
    {
        using var app = new TestApplication();
        app.SignIn(app.Data.PatientId, "Paciente");

        using var response = await app.CreateFeedbackAsync(
            app.Data.AppointmentId, 6);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = app.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Empty(await db.AppointmentFeedbacks.ToListAsync());
    }

    [Fact]
    public async Task Patient_MineReturnsOnlyOwnFeedbacks()
    {
        using var app = new TestApplication();

        app.SeedOwnFeedback(5);
        app.SeedOtherPatientFeedback(2);

        app.SignIn(app.Data.PatientId, "Paciente");

        using var response = await app.Client.GetAsync(
            "/api/appointment-feedback/mine");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var feedbacks = await response.Content
            .ReadFromJsonAsync<List<PatientAppointmentFeedbackDto>>();

        Assert.NotNull(feedbacks);
        var feedback = Assert.Single(feedbacks);

        Assert.Equal(app.Data.AppointmentId, feedback.AppointmentId);
        Assert.Equal(5, feedback.Rating);
    }

    [Fact]
    public async Task Admin_CanSeeFeedbackDetailsAndSummary()
    {
        using var app = new TestApplication();

        app.SeedOwnFeedback(5);
        app.SignIn(app.Data.OwnerUserId, "Administrador");

        using var listResponse = await app.Client.GetAsync(
            "/api/admin/appointment-feedback?rating=5");

        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);

        var page = await listResponse.Content
            .ReadFromJsonAsync<AdminAppointmentFeedbackPageDto>();

        Assert.NotNull(page);
        var item = Assert.Single(page.Items);

        Assert.Equal(app.Data.AppointmentId, item.AppointmentId);
        Assert.Equal("CIT-TEST", item.AppointmentCode);
        Assert.Equal("Paciente de prueba", item.PatientName);
        Assert.Equal("70000001", item.PatientDni);
        Assert.Equal("Profesional de prueba", item.ProfessionalName);
        Assert.Equal("Especialidad de prueba", item.SpecialtyName);
        Assert.Equal(5, item.Rating);

        using var summaryResponse = await app.Client.GetAsync(
            "/api/admin/appointment-feedback/summary?rating=5");

        Assert.Equal(HttpStatusCode.OK, summaryResponse.StatusCode);

        var summary = await summaryResponse.Content
            .ReadFromJsonAsync<AdminAppointmentFeedbackSummaryDto>();

        Assert.NotNull(summary);
        Assert.Equal(1, summary.TotalFeedbacks);
        Assert.Equal(5, summary.AverageRating);
        Assert.Equal(1, summary.Distribution.Single(x => x.Rating == 5).Count);
    }

    [Theory]
    [InlineData("Paciente")]
    [InlineData("Profesional")]
    public async Task OtherRoles_CannotAccessAdminFeedback(string role)
    {
        using var app = new TestApplication();

        var userId = role == "Paciente"
            ? app.Data.PatientId
            : app.Data.OwnerUserId;

        app.SignIn(userId, role);

        using var list = await app.Client.GetAsync(
            "/api/admin/appointment-feedback");

        using var summary = await app.Client.GetAsync(
            "/api/admin/appointment-feedback/summary");

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, summary.StatusCode);
    }

    [Theory]
    [InlineData("Profesional")]
    [InlineData("Administrador")]
    public async Task OtherRoles_CannotCreateOrReadPatientFeedback(string role)
    {
        using var app = new TestApplication();

        var userId = role == "Administrador"
            ? app.Data.OwnerUserId
            : app.Data.OtherUserId;

        app.SignIn(userId, role);

        using var read = await app.Client.GetAsync(
            "/api/appointment-feedback/mine");

        using var write = await app.CreateFeedbackAsync(
            app.Data.AppointmentId, 5);

        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }

    private sealed class TestApplication : IDisposable
    {
        public IHost Host { get; }
        public HttpClient Client { get; }
        public TestAppointments Data { get; }

        public TestApplication(bool attended = true)
        {
            var database = Guid.NewGuid().ToString();

            Host = new HostBuilder()
                .ConfigureWebHost(web => web.UseTestServer()
                    .ConfigureServices(services =>
                    {
                        services.AddDbContext<AppDbContext>(options =>
                            options.UseInMemoryDatabase(database));

                        services.AddScoped<AppointmentFeedbackService>();

                        services.AddControllers()
                            .AddApplicationPart(typeof(AppointmentFeedbackController).Assembly);

                        services.AddAuthentication("Test")
                            .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
                                "Test", _ => { });

                        services.AddAuthorization();
                    })
                    .Configure(app =>
                    {
                        app.UseRouting();
                        app.UseAuthentication();
                        app.UseAuthorization();
                        app.UseEndpoints(endpoints => endpoints.MapControllers());
                    }))
                .Start();

            Client = Host.GetTestClient();

            using var scope = Host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            Data = TestAppointments.Seed(db);

            var appointment = db.Appointments.Single(
                x => x.Id == Data.AppointmentId);

            appointment.Status = attended
                ? AppointmentStatus.Atendida
                : AppointmentStatus.Confirmada;

            db.SaveChanges();
        }

        public void SignIn(Guid userId, string role)
        {
            Client.DefaultRequestHeaders.Add(
                "X-Test-UserId", userId.ToString());

            Client.DefaultRequestHeaders.Add(
                "X-Test-Role", role);
        }

        public Task<HttpResponseMessage> CreateFeedbackAsync(
            Guid appointmentId,
            int rating,
            string? comment = null)
        {
            return Client.PostAsJsonAsync(
                $"/api/appointment-feedback/{appointmentId}",
                new CreateAppointmentFeedbackRequest
                {
                    Rating = rating,
                    Comment = comment
                });
        }

        public void SeedOwnFeedback(int rating)
        {
            using var scope = Host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var appointment = db.Appointments.Single(
                x => x.Id == Data.AppointmentId);

            db.AppointmentFeedbacks.Add(new AppointmentFeedback
            {
                Appointment = appointment,
                AppointmentId = appointment.Id,
                Rating = rating,
                Comment = "Comentario de prueba",
                CreatedAt = DateTimeOffset.UtcNow
            });

            db.SaveChanges();
        }

        public void SeedOtherPatientFeedback(int rating)
        {
            using var scope = Host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var professional = db.Professionals
                .Include(x => x.Specialty)
                .Single(x => x.Id == Data.ProfessionalId);

            var patient = new User
            {
                Dni = "70000004",
                Email = "another-patient@example.test",
                FullName = "Otro paciente",
                Role = "Paciente",
                PasswordHash = "test"
            };

            var start = DateTimeOffset.UtcNow.AddDays(5);

            var slot = new AvailabilitySlot
            {
                Professional = professional,
                StartAt = start,
                EndAt = start.AddMinutes(30),
                IsAvailable = false
            };

            var appointment = new Appointment
            {
                Code = "CIT-OTHER",
                Patient = patient,
                Slot = slot,
                Status = AppointmentStatus.Atendida
            };

            db.AddRange(patient, slot, appointment);
            db.SaveChanges();

            db.AppointmentFeedbacks.Add(new AppointmentFeedback
            {
                Appointment = appointment,
                AppointmentId = appointment.Id,
                Rating = rating,
                Comment = "Otra valoración",
                CreatedAt = DateTimeOffset.UtcNow
            });

            db.SaveChanges();
        }

        public void Dispose()
        {
            Client.Dispose();
            Host.Dispose();
        }
    }

    // Autenticación simulada exclusiva para las pruebas.
    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-UserId", out var id))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity(
                new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, id.ToString()),
                    new Claim(
                        ClaimTypes.Role,
                        Request.Headers["X-Test-Role"].ToString())
                },
                Scheme.Name);

            return Task.FromResult(
                AuthenticateResult.Success(
                    new AuthenticationTicket(
                        new ClaimsPrincipal(identity),
                        Scheme.Name)));
        }
    }
}