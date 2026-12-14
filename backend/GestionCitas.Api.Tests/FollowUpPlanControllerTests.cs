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

public class FollowUpPlanControllerTests
{
    [Fact]
    public async Task Professional_CanCreateAndUpdatePlanForOwnAttendedRecord()
    {
        using var app = new TestApplication(withRecord: true);
        app.SignIn(app.Data.OwnerUserId, "Profesional");

        using var created = await app.SaveAsync(
            "Control en siete días.",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7)),
            visible: true);

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var first = await created.Content.ReadFromJsonAsync<ProfessionalFollowUpPlanDto>();
        Assert.NotNull(first);
        Assert.Equal(app.Data.AppointmentId, first.AppointmentId);
        Assert.Equal(app.Data.PatientId, first.PatientId);
        Assert.Equal(app.Data.ProfessionalId, first.ProfessionalId);
        Assert.True(first.IsVisibleToPatient);

        using var updated = await app.SaveAsync(
            "Control actualizado.",
            null,
            visible: false);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        using var scope = app.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var plan = await db.FollowUpPlans.SingleAsync();
        Assert.Equal(first.Id, plan.Id);
        Assert.Equal("Control actualizado.", plan.Content);
        Assert.False(plan.IsVisibleToPatient);
        Assert.NotNull(plan.UpdatedAt);
    }

    [Fact]
    public async Task Professional_CannotCreatePlanWithoutRecordedAttention()
    {
        using var app = new TestApplication(withRecord: false);
        app.SignIn(app.Data.OwnerUserId, "Profesional");

        using var response = await app.SaveAsync(
            "Contenido que no debe guardarse.",
            null,
            visible: true);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("atención válida", await response.Content.ReadAsStringAsync());

        using var scope = app.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Empty(await db.FollowUpPlans.ToListAsync());
    }

    [Fact]
    public async Task OtherProfessional_CannotReadOrWriteForeignPlan()
    {
        using var app = new TestApplication(withRecord: true);
        app.SeedPlan(visible: true, "Contenido privado del paciente.");
        app.SignIn(app.Data.OtherUserId, "Profesional");

        using var read = await app.Client.GetAsync(
            $"/api/follow-up-plans/appointment/{app.Data.AppointmentId}");
        using var write = await app.SaveAsync("Intento de cambio.", null, true);

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, write.StatusCode);
        Assert.DoesNotContain("Contenido privado", await read.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Patient_SeesOnlyOwnPlansEnabledForVisibility()
    {
        using var app = new TestApplication(withRecord: true);
        var planId = app.SeedPlan(visible: false, "Instrucción inicialmente oculta.");
        app.SignIn(app.Data.PatientId, "Paciente");

        using var hiddenResponse = await app.Client.GetAsync("/api/follow-up-plans/mine");
        var hidden = await hiddenResponse.Content.ReadFromJsonAsync<List<PatientFollowUpPlanDto>>();
        Assert.Equal(HttpStatusCode.OK, hiddenResponse.StatusCode);
        Assert.NotNull(hidden);
        Assert.Empty(hidden);

        using (var scope = app.Host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var plan = await db.FollowUpPlans.SingleAsync(x => x.Id == planId);
            plan.IsVisibleToPatient = true;
            await db.SaveChangesAsync();
        }

        using var visibleResponse = await app.Client.GetAsync("/api/follow-up-plans/mine");
        var visible = await visibleResponse.Content.ReadFromJsonAsync<List<PatientFollowUpPlanDto>>();
        var item = Assert.Single(visible!);
        Assert.Equal(app.Data.AppointmentId, item.AppointmentId);
        Assert.Equal("Instrucción inicialmente oculta.", item.Content);
    }

    [Fact]
    public async Task Save_RejectsEmptyLongOrInvalidDatedPlan()
    {
        using var app = new TestApplication(withRecord: true);
        app.SignIn(app.Data.OwnerUserId, "Profesional");

        using var empty = await app.SaveAsync("   ", null, true);
        using var longContent = await app.SaveAsync(new string('x', 2001), null, true);
        using var invalidDate = await app.SaveAsync(
            "Control.",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)),
            true);

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longContent.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidDate.StatusCode);
    }

    [Theory]
    [InlineData("Paciente")]
    [InlineData("Administrador")]
    public async Task NonProfessionals_CannotManageFollowUpPlans(string role)
    {
        using var app = new TestApplication(withRecord: true);
        app.SignIn(app.Data.PatientId, role);

        using var read = await app.Client.GetAsync(
            $"/api/follow-up-plans/appointment/{app.Data.AppointmentId}");
        using var write = await app.SaveAsync("Control.", null, true);

        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
    }

    private sealed class TestApplication : IDisposable
    {
        public IHost Host { get; }
        public HttpClient Client { get; }
        public TestAppointments Data { get; }

        public TestApplication(bool withRecord)
        {
            var database = Guid.NewGuid().ToString();
            Host = new HostBuilder()
                .ConfigureWebHost(web => web.UseTestServer()
                    .ConfigureServices(services =>
                    {
                        services.AddDbContext<AppDbContext>(options =>
                            options.UseInMemoryDatabase(database));
                        services.AddScoped<FollowUpPlanService>();
                        services.AddControllers()
                            .AddApplicationPart(typeof(FollowUpPlansController).Assembly);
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
            Data = TestAppointments.Seed(db, withRecord);
            db.Appointments.Single(x => x.Id == Data.AppointmentId).Status =
                AppointmentStatus.Atendida;
            db.SaveChanges();
        }

        public void SignIn(Guid userId, string role)
        {
            Client.DefaultRequestHeaders.Add("X-Test-UserId", userId.ToString());
            Client.DefaultRequestHeaders.Add("X-Test-Role", role);
        }

        public Task<HttpResponseMessage> SaveAsync(
            string content,
            DateOnly? nextControlDate,
            bool visible) =>
            Client.PutAsJsonAsync(
                $"/api/follow-up-plans/appointment/{Data.AppointmentId}",
                new SaveFollowUpPlanRequest(content, nextControlDate, visible));

        public Guid SeedPlan(bool visible, string content)
        {
            using var scope = Host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var record = db.MedicalRecords.Single();
            var plan = new FollowUpPlan
            {
                MedicalRecordId = record.Id,
                AppointmentId = Data.AppointmentId,
                PatientId = Data.PatientId,
                ProfessionalId = Data.ProfessionalId,
                Content = content,
                IsVisibleToPatient = visible
            };
            db.FollowUpPlans.Add(plan);
            db.SaveChanges();
            return plan.Id;
        }

        public void Dispose()
        {
            Client.Dispose();
            Host.Dispose();
        }
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-UserId", out var id))
                return Task.FromResult(AuthenticateResult.NoResult());

            var identity = new ClaimsIdentity(
                new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, id.ToString()),
                    new Claim(ClaimTypes.Role, Request.Headers["X-Test-Role"].ToString())
                },
                Scheme.Name);

            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
