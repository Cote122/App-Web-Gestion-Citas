using GestionCitas.Api.Data;
using GestionCitas.Api.Models;
using GestionCitas.Api.Services;
using GestionCitas.Api.Services.Payments;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace GestionCitas.Api.Tests;

public class PaymentsTests
{
    private static AppDbContext Memory(string name) => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(name)
        .ConfigureWarnings(x => x.Ignore(InMemoryEventId.TransactionIgnoredWarning))
        .Options);

    [Fact]
    public async Task PatientCanConfirmAttendanceWithoutEmailRequest_AndCreatesPendingPayment()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new PaymentSqliteDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var data = TestAppointments.Seed(db);

        var result = await new AppointmentService(db).RespondAttendanceAsync(
            data.PatientId,
            data.AppointmentId,
            "Confirmada");

        Assert.Null(result.Error);
        Assert.NotNull(result.Appointment?.Payment);
        Assert.Equal("Pendiente", result.Appointment!.Payment!.Status);
        Assert.Equal(25m, result.Appointment.Payment.Amount);
        Assert.Equal("PEN", result.Appointment.Payment.Currency);
        Assert.Equal(7.14m, result.Appointment.Payment.PayPalAmount);
        Assert.Equal("USD", result.Appointment.Payment.PayPalCurrency);
        Assert.Single(await db.Payments.ToListAsync());
    }

    private sealed class PaymentSqliteDbContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<AvailabilitySlot>().Property(x => x.RowVersion).ValueGeneratedNever();
        }
    }

    [Fact]
    public async Task PayPalLinkAndCapture_PersistAttemptAndPaidReceipt()
    {
        await using var db = Memory(Guid.NewGuid().ToString());
        var data = TestAppointments.Seed(db);
        var appointment = await db.Appointments
            .Include(x => x.Slot).ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty)
            .SingleAsync(x => x.Id == data.AppointmentId);
        appointment.AttendanceStatus = AttendanceConfirmationStatus.Confirmada;
        appointment.Payment = new Payment
        {
            Amount = appointment.Slot.Professional.Specialty.Price,
            Currency = "PEN"
        };
        await db.SaveChangesAsync();

        var gateway = new FakePayPalGateway(7.14m, "USD");
        var service = Service(db, gateway);

        var link = await service.CreatePatientPayPalLinkAsync(data.PatientId, data.AppointmentId);
        Assert.Null(link.Error);
        Assert.Equal("ORDER-TEST", link.Link?.OrderId);
        Assert.Equal(7.14m, link.Link?.Amount);
        Assert.Equal("USD", link.Link?.Currency);

        var capture = await service.CapturePatientPayPalAsync(data.PatientId, "ORDER-TEST");
        Assert.Null(capture.Error);
        Assert.Equal("Pagado", capture.Payment?.Status);
        Assert.Equal("PayPal", capture.Payment?.Method);
        Assert.StartsWith("PAG-", capture.Payment?.ReceiptNumber);
        Assert.Equal(PaymentAttemptStatus.Capturado, (await db.PaymentAttempts.SingleAsync()).Status);
    }

    [Fact]
    public async Task ExpandedCheckout_CreatesSdkOrderWithoutRedirectUrl()
    {
        await using var db = Memory(Guid.NewGuid().ToString());
        var data = TestAppointments.Seed(db);
        var appointment = await db.Appointments
            .Include(x => x.Slot).ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty)
            .SingleAsync(x => x.Id == data.AppointmentId);
        appointment.AttendanceStatus = AttendanceConfirmationStatus.Confirmada;
        appointment.Payment = new Payment { Amount = 25m, Currency = "PEN" };
        await db.SaveChangesAsync();

        var service = Service(db, new FakePayPalGateway(7.14m, "USD"));
        var order = await service.CreatePatientPayPalOrderAsync(data.PatientId, data.AppointmentId);

        Assert.Null(order.Error);
        Assert.Equal("ORDER-TEST", order.Order?.OrderId);
        Assert.Equal(7.14m, order.Order?.Amount);
        var attempt = await db.PaymentAttempts.SingleAsync();
        Assert.Equal(string.Empty, attempt.ApprovalUrl);
        Assert.Equal(7.14m, attempt.ChargedAmount);
        Assert.Equal("USD", attempt.ChargedCurrency);
        Assert.Equal(3.50m, attempt.ExchangeRate);
    }

    [Fact]
    public async Task ExpandedCheckout_ReturnsBrowserSafeConfiguration()
    {
        await using var db = Memory(Guid.NewGuid().ToString());
        var service = Service(db, new FakePayPalGateway(25m, "USD"));

        var configuration = await service.GetPayPalCheckoutConfigurationAsync();

        Assert.Null(configuration.Error);
        Assert.Equal("CLIENT-TOKEN-TEST", configuration.Configuration?.ClientToken);
        Assert.Equal("USD", configuration.Configuration?.Currency);
        Assert.Equal(3.50m, configuration.Configuration?.ExchangeRate);
        Assert.True(configuration.Configuration!.IsSandbox);
    }

    [Fact]
    public async Task CashierCanRegisterCash_AndPayPalCannotOverwritePaidPayment()
    {
        await using var db = Memory(Guid.NewGuid().ToString());
        var data = TestAppointments.Seed(db);
        var cashier = new User
        {
            Dni = "70000004",
            Email = "cashier@example.test",
            FullName = "Caja",
            Role = "Caja",
            PasswordHash = "test"
        };
        var appointment = await db.Appointments
            .Include(x => x.Slot).ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty)
            .SingleAsync(x => x.Id == data.AppointmentId);
        appointment.AttendanceStatus = AttendanceConfirmationStatus.Confirmada;
        appointment.Payment = new Payment { Amount = 25m, Currency = "PEN" };
        db.Users.Add(cashier);
        await db.SaveChangesAsync();

        var service = Service(db, new FakePayPalGateway(25m, "USD"));
        var cash = await service.RegisterCashAsync(appointment.Payment.Id, cashier.Id, "Ventanilla");
        Assert.Null(cash.Error);
        Assert.Equal("Pagado", cash.Payment?.Status);
        Assert.Equal("Efectivo", cash.Payment?.Method);

        var link = await service.CreateCashierPayPalLinkAsync(appointment.Payment.Id);
        Assert.Null(link.Link);
        Assert.Equal("La cita ya está pagada.", link.Error);
    }

    private static PaymentService Service(AppDbContext db, IPayPalGateway gateway)
    {
        var options = Options.Create(new PayPalOptions
        {
            Currency = "USD",
            LocalCurrency = "PEN",
            PenPerUsd = 3.50m
        });
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:FrontendUrl"] = "http://localhost:4200"
            })
            .Build();
        return new PaymentService(
            db,
            gateway,
            options,
            configuration,
            NullLogger<PaymentService>.Instance);
    }

    private sealed class FakePayPalGateway(decimal amount, string currency) : IPayPalGateway
    {
        public Task<string> CreateBrowserSafeClientTokenAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult("CLIENT-TOKEN-TEST");

        public Task<PayPalOrderResult> CreateOrderAsync(
            decimal requestedAmount,
            string requestedCurrency,
            string referenceId,
            string description,
            string? returnUrl,
            string? cancelUrl,
            string idempotencyKey,
            CancellationToken cancellationToken = default)
        {
            Assert.Equal(amount, requestedAmount);
            Assert.Equal(currency, requestedCurrency);
            return Task.FromResult(new PayPalOrderResult(
                "ORDER-TEST",
                "CREATED",
                returnUrl is null ? null : "https://www.sandbox.paypal.com/checkoutnow?token=ORDER-TEST",
                null,
                null,
                null));
        }

        public Task<PayPalOrderResult> CaptureOrderAsync(
            string orderId,
            string idempotencyKey,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new PayPalOrderResult(orderId, "COMPLETED", null, "CAPTURE-TEST", amount, currency));

        public Task<PayPalOrderResult> GetOrderAsync(
            string orderId,
            CancellationToken cancellationToken = default) =>
            CaptureOrderAsync(orderId, string.Empty, cancellationToken);
    }
}
