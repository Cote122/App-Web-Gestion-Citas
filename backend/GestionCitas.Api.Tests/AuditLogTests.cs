using System.Reflection;
using GestionCitas.Api.Controllers;
using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Models;
using GestionCitas.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GestionCitas.Api.Tests;

// HU-33: bitácora de auditoría.
public class AuditLogTests
{
    [Fact]
    public async Task RecordAsync_SavesUserDateAndAction()
    {
        var (services, dbName) = BuildServices();
        var audit = new AuditService(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<AuditService>.Instance);
        var userId = Guid.NewGuid();

        await audit.RecordAsync(new AuditActor(userId, "Admin Demo", "Administrador"), AuditCategories.Specialties,
            "Registro de especialidad", new string('x', 800));

        await using var db = NewDb(dbName);
        var row = await db.AuditLogs.SingleAsync();
        Assert.Equal(userId, row.UserId);
        Assert.Equal("Admin Demo", row.UserName);
        Assert.Equal("Administrador", row.UserRole);
        Assert.Equal(AuditCategories.Specialties, row.Category);
        Assert.Equal("Registro de especialidad", row.Action);
        Assert.Equal(500, row.Detail.Length);
        Assert.True(row.CreatedAt > DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task RecordAsync_WhenStorageFails_DoesNotThrow()
    {
        // Sin base de datos registrada: la bitácora falla, pero la operación principal no se interrumpe.
        var services = new ServiceCollection().BuildServiceProvider();
        var audit = new AuditService(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<AuditService>.Instance);

        await audit.RecordAsync(null, AuditCategories.Session, "Inicio de sesión fallido", "Usuario ingresado: x");
    }

    [Fact]
    public async Task Get_FiltersByCategoryAndSearch_NewestFirst()
    {
        var dbName = Guid.NewGuid().ToString();
        await using (var seed = NewDb(dbName))
        {
            var now = DateTimeOffset.UtcNow;
            seed.AuditLogs.AddRange(
                Log(now.AddMinutes(-3), AuditCategories.Session, "Inicio de sesión", "Ana Pérez"),
                Log(now.AddMinutes(-2), AuditCategories.Specialties, "Registro de especialidad", "Cardiología"),
                Log(now.AddMinutes(-1), AuditCategories.Session, "Inicio de sesión fallido", "Usuario ingresado: 123"));
            await seed.SaveChangesAsync();
        }

        await using var db = NewDb(dbName);
        var controller = new AdminAuditController(db);

        var result = Assert.IsType<OkObjectResult>(await controller.Get(new AuditFilter { Category = AuditCategories.Session }, default));
        var page = Assert.IsType<AuditPageDto>(result.Value);
        Assert.Equal(2, page.Total);
        Assert.Equal("Inicio de sesión fallido", page.Items[0].Action);

        result = Assert.IsType<OkObjectResult>(await controller.Get(new AuditFilter { Search = "cardio" }, default));
        page = Assert.IsType<AuditPageDto>(result.Value);
        Assert.Equal("Registro de especialidad", Assert.Single(page.Items).Action);
    }

    [Fact]
    public async Task Get_RejectsInvalidFilters()
    {
        await using var db = NewDb(Guid.NewGuid().ToString());
        var controller = new AdminAuditController(db);

        Assert.IsType<BadRequestObjectResult>(await controller.Get(new AuditFilter { Category = "Otra" }, default));
        Assert.IsType<BadRequestObjectResult>(await controller.Get(
            new AuditFilter { From = new DateOnly(2026, 12, 10), To = new DateOnly(2026, 12, 1) }, default));
    }

    [Fact]
    public void AuditEndpoints_AreAdminOnly_AndReadOnly()
    {
        var authorize = typeof(AdminAuditController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal("Administrador", authorize?.Roles);

        // Solo consultas: no existen rutas para crear, editar ni borrar registros.
        var verbs = typeof(AdminAuditController).GetMethods()
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>())
            .SelectMany(a => a.HttpMethods)
            .Distinct();
        Assert.Equal(["GET"], verbs);
    }

    private static AuditLog Log(DateTimeOffset at, string category, string action, string detail) =>
        new() { CreatedAt = at, UserName = "Admin Demo", UserRole = "Administrador", Category = category, Action = action, Detail = detail };

    private static (ServiceProvider Services, string DbName) BuildServices()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName))
            .BuildServiceProvider();
        return (services, dbName);
    }

    private static AppDbContext NewDb(string name) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(name).Options);
}
