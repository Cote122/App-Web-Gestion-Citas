using GestionCitas.Api.Data;
using GestionCitas.Api.Models;
using GestionCitas.Api.Services;
using GestionCitas.Api.Services.Payments;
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
    public async Task ConfirmingAttendance_CreatesPendingPayment_UsingSpecialtyPrice()
    {
        await using var db = Memory(Guid.NewGuid().ToString());
        var data = TestAppointments.Seed(db);
        var appointment = await db.Appointments.SingleAsync(x => x.Id == data.AppointmentId);
        appointment.AttendanceRequestedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        var result = await new AppointmentService(db).RespondAttendanceAsync(
            data.PatientId,
            data.AppointmentId,
            "Confirmada");

        Assert.Null(result.Error);
        Assert.NotNull(result.Appointment?.Payment);
        Assert.Equal("Pendiente", result.Appointment!.Payment!.Status);
        Assert.Equal(25m, result.Appointment.Payment.Amount);
        Assert.Equal("USD", result.Appointment.Payment.Currency);
        Assert.Single(await db.Payments.ToListAsync());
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
            Currency = "USD"
        };
        await db.SaveChangesAsync();

        var gateway = new FakePayPalGateway(appointment.Payment.Amount, appointment.Payment.Currency);
        var service = Service(db, gateway);

        var link = await service.CreatePatientPayPalLinkAsync(data.PatientId, data.AppointmentId);
        Assert.Null(link.Error);
        Assert.Equal("ORDER-TEST", link.Link?.OrderId);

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
        appointment.Payment = new Payment { Amount = 25m, Currency = "USD" };
        await db.SaveChangesAsync();

        var service = Service(db, new FakePayPalGateway(25m, "USD"));
        var order = await service.CreatePatientPayPalOrderAsync(data.PatientId, data.AppointmentId);

        Assert.Null(order.Error);
        Assert.Equal("ORDER-TEST", order.Order?.OrderId);
        Assert.Equal(string.Empty, (await db.PaymentAttempts.SingleAsync()).ApprovalUrl);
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
        appointment.Payment = new Payment { Amount = 25m, Currency = "USD" };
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
        var options = Options.Create(new PayPalOptions { Currency = "USD" });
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
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new PayPalOrderResult(
                "ORDER-TEST",
                "CREATED",
                returnUrl is null ? null : "https://www.sandbox.paypal.com/checkoutnow?token=ORDER-TEST",
                null,
                null,
                null));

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
