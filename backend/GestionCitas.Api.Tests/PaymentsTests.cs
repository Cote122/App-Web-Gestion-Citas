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
        var pendingAppointment = await db.Appointments.SingleAsync(x => x.Id == data.AppointmentId);
        Assert.Equal(AttendanceConfirmationStatus.Pendiente, pendingAppointment.AttendanceStatus);
        Assert.Null(pendingAppointment.AttendanceRespondedAt);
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
        appointment.Payment = new Payment
        {
            Amount = appointment.Slot.Professional.Specialty.Price,
            Currency = "PEN"
        };
        db.Payments.Add(appointment.Payment);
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
        Assert.Equal("PayPal", capture.Payment?.Channel);
        Assert.StartsWith("PAG-", capture.Payment?.ReceiptNumber);
        Assert.Equal(PaymentAttemptStatus.Capturado, (await db.PaymentAttempts.SingleAsync()).Status);
        Assert.Equal(AttendanceConfirmationStatus.Confirmada, appointment.AttendanceStatus);
        Assert.NotNull(appointment.AttendanceRespondedAt);
        var receiptEmail = await db.NotificationOutbox.SingleAsync(
            x => x.Type == "PaymentConfirmationReceipt");
        Assert.Equal(data.AppointmentId, receiptEmail.RelatedAppointmentId);
        Assert.Equal("patient@example.test", receiptEmail.RecipientEmail);
        Assert.Contains(capture.Payment!.ReceiptNumber!, receiptEmail.Body);
        Assert.Contains("Cuenta PayPal", receiptEmail.Body);
        Assert.Contains("asistencia quedó confirmada", receiptEmail.Body);
        Assert.Contains("<table", receiptEmail.Body);
    }

    [Fact]
    public async Task ExpandedCheckout_CreatesSdkOrderWithoutRedirectUrl()
    {
        await using var db = Memory(Guid.NewGuid().ToString());
        var data = TestAppointments.Seed(db);
        var appointment = await db.Appointments
            .Include(x => x.Slot).ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty)
            .SingleAsync(x => x.Id == data.AppointmentId);
        appointment.Payment = new Payment { Amount = 25m, Currency = "PEN" };
        db.Payments.Add(appointment.Payment);
        await db.SaveChangesAsync();

        var service = Service(db, new FakePayPalGateway(7.14m, "USD"));
        var order = await service.CreatePatientPayPalOrderAsync(
            data.PatientId, data.AppointmentId, PaymentChannel.Tarjeta);

        Assert.Null(order.Error);
        Assert.Equal("ORDER-TEST", order.Order?.OrderId);
        Assert.Equal(7.14m, order.Order?.Amount);
        var attempt = await db.PaymentAttempts.SingleAsync();
        Assert.Equal(string.Empty, attempt.ApprovalUrl);
        Assert.Equal(7.14m, attempt.ChargedAmount);
        Assert.Equal("USD", attempt.ChargedCurrency);
        Assert.Equal(3.50m, attempt.ExchangeRate);
        Assert.Equal(PaymentChannel.Tarjeta, attempt.Channel);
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
        appointment.Payment = new Payment { Amount = 25m, Currency = "PEN" };
        db.Payments.Add(appointment.Payment);
        db.Users.Add(cashier);
        await db.SaveChangesAsync();

        var service = Service(db, new FakePayPalGateway(25m, "USD"));
        var cash = await service.RegisterCashAsync(appointment.Payment.Id, cashier.Id, "Ventanilla");
        Assert.Null(cash.Error);
        Assert.Equal("Pagado", cash.Payment?.Status);
        Assert.Equal("Efectivo", cash.Payment?.Method);
        Assert.Equal("Efectivo", cash.Payment?.Channel);
        Assert.Equal(AttendanceConfirmationStatus.Confirmada, appointment.AttendanceStatus);
        var cashReceipt = (await db.NotificationOutbox.SingleAsync(
            x => x.Type == "PaymentConfirmationReceipt")).Body;
        Assert.Contains("Medio de pago", cashReceipt);
        Assert.Contains("Efectivo", cashReceipt);

        var link = await service.CreateCashierPayPalLinkAsync(appointment.Payment.Id);
        Assert.Null(link.Link);
        Assert.Equal("La cita ya está pagada.", link.Error);

        var resend = await service.ResendPaymentReceiptAsync(
            appointment.Payment.Id, cashier.Id, "alternate@example.test");
        Assert.Null(resend.Error);
        Assert.False(resend.IsRefund);
        Assert.Equal("alternate@example.test", resend.Email);
        var receiptEmails = await db.NotificationOutbox
            .Where(x => x.Type.StartsWith("PaymentConfirmationReceipt"))
            .OrderBy(x => x.CreatedAt)
            .ToListAsync();
        Assert.Equal(2, receiptEmails.Count);
        Assert.Equal("alternate@example.test", receiptEmails[1].RecipientEmail);
        Assert.Contains("Efectivo", receiptEmails[1].Body);
        Assert.Single(await db.AppointmentAuditLogs
            .Where(x => x.EventType == "PaymentReceiptResent")
            .ToListAsync());

        var invalidResend = await service.ResendPaymentReceiptAsync(
            appointment.Payment.Id, cashier.Id, "correo-invalido");
        Assert.Null(invalidResend.Email);
        Assert.Equal("Ingresa un correo destinatario válido.", invalidResend.Error);
    }

    [Fact]
    public async Task ApprovedWebhook_CapturesPaymentAndConfirmsAttendanceAutomatically()
    {
        await using var db = Memory(Guid.NewGuid().ToString());
        var data = TestAppointments.Seed(db);
        var appointment = await db.Appointments
            .Include(x => x.Slot).ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty)
            .SingleAsync(x => x.Id == data.AppointmentId);
        appointment.Payment = new Payment { Amount = 25m, Currency = "PEN" };
        db.Payments.Add(appointment.Payment);
        await db.SaveChangesAsync();

        var service = Service(db, new FakePayPalGateway(7.14m, "USD"));
        var order = await service.CreatePatientPayPalOrderAsync(
            data.PatientId, data.AppointmentId, PaymentChannel.PayPal);
        Assert.NotNull(order.Order);

        var accepted = await service.ProcessPayPalWebhookAsync(
            new PayPalWebhookHeaders("T-1", "2026-12-09T00:00:00Z", "https://example.test/cert", "SHA256withRSA", "signature"),
            """
            {
              "id": "WH-TEST",
              "event_type": "CHECKOUT.ORDER.APPROVED",
              "resource": { "id": "ORDER-TEST" }
            }
            """);

        Assert.True(accepted);
        Assert.Equal(PaymentStatus.Pagado, appointment.Payment.Status);
        Assert.Equal(PaymentChannel.PayPal, appointment.Payment.Channel);
        Assert.Equal(AttendanceConfirmationStatus.Confirmada, appointment.AttendanceStatus);
        Assert.NotNull(appointment.AttendanceRespondedAt);

        var acceptedAgain = await service.ProcessPayPalWebhookAsync(
            new PayPalWebhookHeaders("T-2", "2026-12-09T00:00:01Z", "https://example.test/cert", "SHA256withRSA", "signature"),
            """
            {
              "id": "WH-TEST-DUPLICATE",
              "event_type": "CHECKOUT.ORDER.APPROVED",
              "resource": { "id": "ORDER-TEST" }
            }
            """);
        Assert.True(acceptedAgain);
        Assert.Single(await db.NotificationOutbox
            .Where(x => x.Type == "PaymentConfirmationReceipt")
            .ToListAsync());
    }

    [Fact]
    public async Task CashierCanRefundPayPalPayment_AndAttendanceAndEmailAreUpdated()
    {
        await using var db = Memory(Guid.NewGuid().ToString());
        var data = TestAppointments.Seed(db);
        var cashier = new User
        {
            Dni = "70000006", Email = "cashier-refund@example.test", FullName = "Caja Extornos",
            Role = "Caja", PasswordHash = "test"
        };
        var appointment = await db.Appointments
            .Include(x => x.Slot).ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty)
            .SingleAsync(x => x.Id == data.AppointmentId);
        appointment.Payment = new Payment { Amount = 25m, Currency = "PEN" };
        db.Payments.Add(appointment.Payment);
        db.Users.Add(cashier);
        await db.SaveChangesAsync();

        var service = Service(db, new FakePayPalGateway(7.14m, "USD"));
        await service.CreatePatientPayPalOrderAsync(data.PatientId, data.AppointmentId, PaymentChannel.Tarjeta);
        await service.CapturePatientPayPalAsync(data.PatientId, "ORDER-TEST");
        var result = await service.RefundPaymentAsync(
            appointment.Payment.Id, cashier.Id, "Urgencia del paciente");

        Assert.Null(result.Error);
        Assert.Equal("Completado", result.Payment?.RefundStatus);
        Assert.StartsWith("EXT-", result.Payment?.RefundNumber);
        Assert.Equal(AttendanceConfirmationStatus.NoAsistira, appointment.AttendanceStatus);
        var refund = await db.PaymentRefunds.SingleAsync();
        Assert.Equal("REFUND-TEST", refund.ProviderRefundId);
        Assert.Equal(7.14m, refund.ProviderAmount);
        Assert.Equal("USD", refund.ProviderCurrency);
        Assert.Contains("Urgencia del paciente", (await db.NotificationOutbox.SingleAsync(
            x => x.Type == "PaymentRefundConfirmation")).Body);
        Assert.Single(await db.AppointmentAuditLogs.Where(x => x.EventType == "PaymentRefunded").ToListAsync());

        var resend = await service.ResendPaymentReceiptAsync(
            appointment.Payment.Id, cashier.Id, "refund-copy@example.test");
        Assert.Null(resend.Error);
        Assert.True(resend.IsRefund);
        Assert.Equal("refund-copy@example.test", resend.Email);
        var refundEmails = await db.NotificationOutbox
            .Where(x => x.Type.StartsWith("PaymentRefundConfirmation"))
            .OrderBy(x => x.CreatedAt)
            .ToListAsync();
        Assert.Equal(2, refundEmails.Count);
        Assert.Equal("refund-copy@example.test", refundEmails[1].RecipientEmail);
        Assert.Contains(refund.RefundNumber, refundEmails[1].Body);
        Assert.Single(await db.AppointmentAuditLogs
            .Where(x => x.EventType == "PaymentRefundReceiptResent").ToListAsync());

        var duplicate = await service.RefundPaymentAsync(
            appointment.Payment.Id, cashier.Id, "Otro motivo");
        Assert.Equal("Este pago ya fue extornado.", duplicate.Error);
        Assert.Single(await db.PaymentRefunds.ToListAsync());
    }

    [Fact]
    public async Task Reports_SeparateCashPayPalAndCard_AndCalculateOwnCash()
    {
        await using var db = Memory(Guid.NewGuid().ToString());
        var cashier = new User
        {
            Dni = "70000005",
            Email = "cashier-report@example.test",
            FullName = "Caja Reporte",
            Role = "Caja",
            PasswordHash = "test"
        };
        var paidAt = new DateTimeOffset(
            PaymentReportService.Today.ToDateTime(new TimeOnly(10, 0)),
            TimeSpan.FromHours(-5));
        db.Users.Add(cashier);
        var cashPayment = PaidPayment(40m, PaymentChannel.Efectivo, paidAt, cashier.Id);
        cashPayment.Refund = new PaymentRefund
        {
            Payment = cashPayment,
            RefundNumber = "EXT-TEST-0001",
            Amount = 40m,
            Currency = "PEN",
            Status = PaymentRefundStatus.Completado,
            Reason = "Prueba de reporte",
            RequestedByCashier = cashier,
            RequestedByCashierId = cashier.Id,
            RequestedAt = paidAt,
            CompletedAt = paidAt
        };
        db.Payments.AddRange(
            cashPayment,
            PaidPayment(25m, PaymentChannel.PayPal, paidAt),
            PaidPayment(35m, PaymentChannel.Tarjeta, paidAt));
        await db.SaveChangesAsync();

        var service = new PaymentReportService(db);
        var cashierSummary = await service.CashierDailyAsync(cashier.Id, PaymentReportService.Today);
        var adminReport = await service.AdminReportAsync(
            PaymentReportService.Today, PaymentReportService.Today);

        Assert.Equal(100m, cashierSummary.ClinicTotal);
        Assert.Equal(0m, cashierSummary.OwnCashTotal);
        Assert.Equal(40m, cashierSummary.RefundTotal);
        Assert.Equal(60m, cashierSummary.NetTotal);
        Assert.Equal(25m, cashierSummary.PayPalTotal);
        Assert.Equal(35m, cashierSummary.CardTotal);
        Assert.Equal(100m, adminReport.Total);
        Assert.Equal(40m, adminReport.RefundTotal);
        Assert.Equal(60m, adminReport.NetTotal);
        Assert.Equal(3, adminReport.PaymentsCount);
        Assert.Single(adminReport.CashByCashier);
        var history = Assert.Single(adminReport.Refunds);
        Assert.Equal("EXT-TEST-0001", history.RefundNumber);
        Assert.Equal(cashier.Id, history.CashierId);
        Assert.Equal("Caja Reporte", history.Cashier);
        Assert.Equal("Prueba de reporte", history.Reason);
    }

    private static Payment PaidPayment(
        decimal amount,
        PaymentChannel channel,
        DateTimeOffset paidAt,
        Guid? cashierId = null)
    {
        var suffix = Guid.NewGuid().ToString("N");
        var patient = new User
        {
            Dni = suffix[..8],
            Email = $"patient-{suffix}@example.test",
            FullName = "Paciente de reporte",
            Role = "Paciente",
            PasswordHash = "test"
        };
        var specialty = new Specialty { Name = $"Especialidad {suffix[..8]}", Price = amount };
        var professional = new Professional
        {
            FullName = "Profesional de reporte",
            Specialty = specialty,
            Office = "Consultorio de prueba"
        };
        var slot = new AvailabilitySlot
        {
            Professional = professional,
            StartAt = paidAt,
            EndAt = paidAt.AddMinutes(30),
            IsAvailable = false
        };
        var appointment = new Appointment
        {
            Code = $"CIT-{suffix[..8]}",
            Patient = patient,
            Slot = slot
        };

        return new Payment
        {
            Appointment = appointment,
            Amount = amount,
            Currency = "PEN",
            Status = PaymentStatus.Pagado,
            Method = channel == PaymentChannel.Efectivo ? PaymentMethod.Efectivo : PaymentMethod.PayPal,
            Channel = channel,
            PaidAt = paidAt,
            ReceiptNumber = $"PAG-TEST-{suffix[..8]}",
            RegisteredByCashierId = cashierId
        };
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

        public Task<PayPalRefundResult> RefundCaptureAsync(
            string captureId,
            string idempotencyKey,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new PayPalRefundResult("REFUND-TEST", "COMPLETED", amount, currency));

        public Task<bool> VerifyWebhookSignatureAsync(
            PayPalWebhookHeaders headers,
            string webhookEventJson,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}
