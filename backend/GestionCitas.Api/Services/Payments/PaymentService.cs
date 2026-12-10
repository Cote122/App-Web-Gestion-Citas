using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text.Json;
using GestionCitas.Api.Common;
using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GestionCitas.Api.Services.Payments;

public class PaymentService(
    AppDbContext db,
    IPayPalGateway payPal,
    IOptions<PayPalOptions> options,
    IConfiguration configuration,
    ILogger<PaymentService> logger)
{
    private readonly PayPalOptions settings = options.Value;

    public async Task<(PayPalCheckoutConfigurationDto? Configuration, string? Error)>
        GetPayPalCheckoutConfigurationAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var clientToken = await payPal.CreateBrowserSafeClientTokenAsync(cancellationToken);
            return (new PayPalCheckoutConfigurationDto(
                clientToken,
                settings.Currency.ToUpperInvariant(),
                settings.PenPerUsd,
                settings.BaseUrl.Contains("sandbox", StringComparison.OrdinalIgnoreCase)), null);
        }
        catch (PayPalGatewayException exception)
        {
            return (null, GatewayMessage(exception));
        }
    }

    public async Task<(PaymentSummaryDto? Payment, string? Error)> GetPatientPaymentAsync(
        Guid patientId,
        Guid appointmentId,
        CancellationToken cancellationToken = default)
    {
        var appointment = await PatientAppointmentQuery(patientId, appointmentId)
            .FirstOrDefaultAsync(cancellationToken);
        if (appointment is null) return (null, "Cita no encontrada.");
        if (appointment.Payment is null)
            return (null, "Primero indica que asistirás para habilitar el pago.");

        return (ToSummary(appointment.Payment, settings), null);
    }

    public async Task<(PayPalLinkDto? Link, string? Error)> CreatePatientPayPalLinkAsync(
        Guid patientId,
        Guid appointmentId,
        CancellationToken cancellationToken = default)
    {
        var appointment = await PatientAppointmentQuery(patientId, appointmentId)
            .FirstOrDefaultAsync(cancellationToken);
        if (appointment is null) return (null, "Cita no encontrada.");
        if (appointment.Payment is null)
            return (null, "Primero indica que asistirás para habilitar el pago.");

        return await CreatePayPalLinkAsync(appointment.Payment, cancellationToken);
    }

    public async Task<(PayPalOrderDto? Order, string? Error)> CreatePatientPayPalOrderAsync(
        Guid patientId,
        Guid appointmentId,
        PaymentChannel channel,
        CancellationToken cancellationToken = default)
    {
        var appointment = await PatientAppointmentQuery(patientId, appointmentId)
            .FirstOrDefaultAsync(cancellationToken);
        if (appointment is null) return (null, "Cita no encontrada.");
        if (appointment.Payment is null)
            return (null, "Primero indica que asistirás para habilitar el pago.");

        var payment = appointment.Payment;
        if (channel is not PaymentChannel.PayPal and not PaymentChannel.Tarjeta)
            return (null, "Selecciona PayPal o tarjeta como medio de pago.");

        var (attempt, error) = await CreatePayPalOrderAsync(payment, false, channel, cancellationToken);
        return attempt is null
            ? (null, error)
            : (new PayPalOrderDto(
                payment.Id,
                attempt.ProviderOrderId,
                payment.Status.ToString(),
                attempt.ChargedAmount,
                attempt.ChargedCurrency), null);
    }

    public async Task<(PayPalLinkDto? Link, string? Error)> CreateCashierPayPalLinkAsync(
        Guid paymentId,
        CancellationToken cancellationToken = default)
    {
        var payment = await PaymentQuery().FirstOrDefaultAsync(x => x.Id == paymentId, cancellationToken);
        return payment is null
            ? (null, "Pago no encontrado.")
            : await CreatePayPalLinkAsync(payment, cancellationToken);
    }

    public async Task<(PaymentSummaryDto? Payment, string? Error)> CapturePatientPayPalAsync(
        Guid patientId,
        string orderId,
        CancellationToken cancellationToken = default)
    {
        var attempt = await db.PaymentAttempts
            .Include(x => x.Payment).ThenInclude(x => x.Appointment).ThenInclude(x => x.Patient)
            .Include(x => x.Payment).ThenInclude(x => x.Appointment).ThenInclude(x => x.Slot)
                .ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty)
            .FirstOrDefaultAsync(
                x => x.ProviderOrderId == orderId && x.Payment.Appointment.PatientId == patientId,
                cancellationToken);
        if (attempt is null) return (null, "No se encontró la operación de PayPal.");
        if (attempt.Payment.Status == PaymentStatus.Pagado)
            return (ToSummary(attempt.Payment, settings), null);
        if (attempt.Status != PaymentAttemptStatus.Creado)
            return (null, "Este enlace de pago ya no está vigente.");

        PayPalOrderResult result;
        try
        {
            result = await payPal.CaptureOrderAsync(
                orderId,
                $"capture-{attempt.Id:N}",
                cancellationToken);
        }
        catch (PayPalGatewayException exception)
        {
            await MarkFailedAsync(attempt, GatewayMessage(exception), cancellationToken);
            return (null, attempt.FailureReason);
        }

        var validationError = ValidateCompletedPayment(attempt, result);
        if (validationError is not null)
        {
            await MarkFailedAsync(attempt, validationError, cancellationToken);
            return (null, validationError);
        }

        ApplyFundingSource(attempt, result.FundingSource);
        MarkPaid(attempt.Payment, attempt, result.CaptureId!, PaymentMethod.PayPal, null);
        await db.SaveChangesAsync(cancellationToken);
        return (ToSummary(attempt.Payment, settings), null);
    }

    public async Task<(PaymentSummaryDto? Payment, string? Error)> CancelPatientPayPalAsync(
        Guid patientId,
        string orderId,
        CancellationToken cancellationToken = default)
    {
        var attempt = await db.PaymentAttempts
            .Include(x => x.Payment).ThenInclude(x => x.Attempts)
            .Include(x => x.Payment).ThenInclude(x => x.Appointment).ThenInclude(x => x.Slot)
            .FirstOrDefaultAsync(
                x => x.ProviderOrderId == orderId && x.Payment.Appointment.PatientId == patientId,
                cancellationToken);
        if (attempt is null) return (null, "No se encontró la operación de PayPal.");
        if (attempt.Payment.Status == PaymentStatus.Pagado)
            return (ToSummary(attempt.Payment, settings), null);

        if (attempt.Status == PaymentAttemptStatus.Creado)
        {
            var now = PeruClock.Now;
            attempt.Status = PaymentAttemptStatus.Cancelado;
            attempt.CompletedAt = now;
            attempt.FailureReason = "El paciente canceló el pago en PayPal.";
            attempt.Payment.Status = PaymentStatus.Fallido;
            attempt.Payment.FailureReason = attempt.FailureReason;
            attempt.Payment.UpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
        }

        return (ToSummary(attempt.Payment, settings), null);
    }

    public async Task<bool> ProcessPayPalWebhookAsync(
        PayPalWebhookHeaders headers,
        string webhookEventJson,
        CancellationToken cancellationToken = default)
    {
        if (!await payPal.VerifyWebhookSignatureAsync(headers, webhookEventJson, cancellationToken))
            return false;

        using var document = JsonDocument.Parse(webhookEventJson);
        var root = document.RootElement;
        var eventId = JsonString(root, "id") ?? "sin-id";
        var eventType = JsonString(root, "event_type") ?? string.Empty;
        if (!root.TryGetProperty("resource", out var resource))
        {
            logger.LogWarning("Webhook PayPal {EventId} sin recurso. Tipo: {EventType}", eventId, eventType);
            return true;
        }

        if (eventType == "PAYMENT.CAPTURE.REFUNDED")
        {
            await CompleteRefundWebhookAsync(eventId, resource, cancellationToken);
            return true;
        }

        var orderId = eventType == "CHECKOUT.ORDER.APPROVED"
            ? JsonString(resource, "id")
            : RelatedOrderId(resource) ??
              (eventType == "CHECKOUT.PAYMENT-APPROVAL.REVERSED" ? JsonString(resource, "id") : null);
        if (string.IsNullOrWhiteSpace(orderId))
        {
            logger.LogInformation(
                "Webhook PayPal {EventId} ignorado porque no contiene una orden. Tipo: {EventType}",
                eventId,
                eventType);
            return true;
        }

        var attempt = await db.PaymentAttempts
            .Include(x => x.Payment).ThenInclude(x => x.Attempts)
            .Include(x => x.Payment).ThenInclude(x => x.Appointment).ThenInclude(x => x.Patient)
            .Include(x => x.Payment).ThenInclude(x => x.Appointment).ThenInclude(x => x.Slot)
                .ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty)
            .FirstOrDefaultAsync(x => x.ProviderOrderId == orderId, cancellationToken);
        if (attempt is null)
        {
            logger.LogWarning(
                "Webhook PayPal {EventId} corresponde a una orden desconocida: {OrderId}",
                eventId,
                orderId);
            return true;
        }

        if (attempt.Payment.Status == PaymentStatus.Pagado)
            return true;

        switch (eventType)
        {
            case "CHECKOUT.ORDER.APPROVED":
                await CaptureApprovedWebhookAsync(attempt, cancellationToken);
                break;

            case "PAYMENT.CAPTURE.COMPLETED":
                await CompleteCaptureWebhookAsync(attempt, resource, cancellationToken);
                break;

            case "PAYMENT.CAPTURE.PENDING":
                attempt.Payment.Status = PaymentStatus.EnProceso;
                attempt.Payment.FailureReason = null;
                attempt.Payment.UpdatedAt = PeruClock.Now;
                await db.SaveChangesAsync(cancellationToken);
                break;

            case "PAYMENT.CAPTURE.DENIED":
            case "CHECKOUT.PAYMENT-APPROVAL.REVERSED":
                if (attempt.AttemptNumber == attempt.Payment.Attempts.Max(x => x.AttemptNumber))
                {
                    var reason = eventType == "PAYMENT.CAPTURE.DENIED"
                        ? "PayPal rechazó la captura automática del pago."
                        : "PayPal revirtió la aprobación antes de completar el pago.";
                    await MarkFailedAsync(attempt, reason, cancellationToken);
                }
                break;

            default:
                logger.LogInformation(
                    "Webhook PayPal {EventId} verificado e ignorado. Tipo: {EventType}",
                    eventId,
                    eventType);
                break;
        }

        return true;
    }

    private async Task CompleteRefundWebhookAsync(
        string eventId,
        JsonElement resource,
        CancellationToken cancellationToken)
    {
        var relatedCaptureId = RelatedCaptureId(resource);
        var captureId = relatedCaptureId ?? JsonString(resource, "id");
        if (string.IsNullOrWhiteSpace(captureId))
        {
            logger.LogInformation("Webhook de devolución {EventId} sin identificador de captura.", eventId);
            return;
        }

        var payment = await PaymentQuery().FirstOrDefaultAsync(
            x => x.Attempts.Any(a => a.CaptureId == captureId), cancellationToken);
        if (payment?.Refund is null)
        {
            logger.LogWarning("Webhook de devolución {EventId} corresponde a una captura desconocida: {CaptureId}",
                eventId, captureId);
            return;
        }

        if (relatedCaptureId is not null)
            payment.Refund.ProviderRefundId ??= JsonString(resource, "id");
        CompleteRefund(payment, payment.Refund);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task CaptureApprovedWebhookAsync(
        PaymentAttempt attempt,
        CancellationToken cancellationToken)
    {
        if (attempt.Status is PaymentAttemptStatus.Cancelado or PaymentAttemptStatus.Reemplazado)
            return;

        PayPalOrderResult result;
        try
        {
            result = await payPal.CaptureOrderAsync(
                attempt.ProviderOrderId,
                $"capture-{attempt.Id:N}",
                cancellationToken);
        }
        catch (PayPalGatewayException exception)
        {
            var reason = GatewayMessage(exception);
            attempt.FailureReason = reason;
            attempt.Payment.Status = PaymentStatus.Fallido;
            attempt.Payment.FailureReason = reason;
            attempt.Payment.UpdatedAt = PeruClock.Now;
            await db.SaveChangesAsync(cancellationToken);
            throw;
        }

        var validationError = ValidateCompletedPayment(attempt, result);
        if (validationError is not null)
        {
            await MarkFailedAsync(attempt, validationError, cancellationToken);
            return;
        }

        ApplyFundingSource(attempt, result.FundingSource);
        MarkPaid(attempt.Payment, attempt, result.CaptureId!, PaymentMethod.PayPal, null);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task CompleteCaptureWebhookAsync(
        PaymentAttempt attempt,
        JsonElement resource,
        CancellationToken cancellationToken)
    {
        var amountValue = resource.TryGetProperty("amount", out var amount)
            ? JsonString(amount, "value")
            : null;
        var currency = resource.TryGetProperty("amount", out amount)
            ? JsonString(amount, "currency_code")
            : null;
        decimal? capturedAmount = decimal.TryParse(
            amountValue,
            NumberStyles.Number,
            CultureInfo.InvariantCulture,
            out var parsedAmount)
                ? parsedAmount
                : null;
        var result = new PayPalOrderResult(
            attempt.ProviderOrderId,
            JsonString(resource, "status") ?? "",
            null,
            JsonString(resource, "id"),
            capturedAmount,
            currency);
        var validationError = ValidateCompletedPayment(attempt, result);
        if (validationError is not null)
        {
            await MarkFailedAsync(attempt, validationError, cancellationToken);
            return;
        }

        MarkPaid(attempt.Payment, attempt, result.CaptureId!, PaymentMethod.PayPal, null);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<List<CashierPaymentDto>> CashierPaymentsAsync(
        string? search,
        string? status,
        CancellationToken cancellationToken = default)
    {
        await EnsureConfirmedPaymentsAsync(cancellationToken);

        var query = PaymentQuery().AsNoTracking()
            .Where(x => x.Appointment.AttendanceStatus != AttendanceConfirmationStatus.NoAsistira || x.Refund != null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                x.Appointment.Code.Contains(term) ||
                x.Appointment.Patient.Dni.Contains(term) ||
                x.Appointment.Patient.FullName.Contains(term));
        }

        if (Enum.TryParse<PaymentStatus>(status, true, out var parsedStatus))
            query = query.Where(x => x.Status == parsedStatus);

        var rows = await query
            .OrderBy(x => x.Status == PaymentStatus.Pagado)
            .ThenBy(x => x.Appointment.Slot.StartAt)
            .ToListAsync(cancellationToken);
        return rows.Select(ToCashierDto).ToList();
    }

    public async Task<(CashierPaymentDto? Payment, string? Error)> RegisterCashAsync(
        Guid paymentId,
        Guid cashierId,
        string? notes,
        CancellationToken cancellationToken = default)
    {
        if (notes?.Length > 500) return (null, "La observación no puede superar 500 caracteres.");

        var payment = await PaymentQuery().FirstOrDefaultAsync(x => x.Id == paymentId, cancellationToken);
        if (payment is null) return (null, "Pago no encontrado.");
        if (payment.Status == PaymentStatus.Pagado)
            return (null, "El pago ya fue registrado.");

        foreach (var attempt in payment.Attempts.Where(x => x.Status == PaymentAttemptStatus.Creado))
        {
            attempt.Status = PaymentAttemptStatus.Reemplazado;
            attempt.CompletedAt = PeruClock.Now;
            attempt.FailureReason = "El pago se registró en efectivo por Caja.";
        }

        MarkPaid(payment, null, null, PaymentMethod.Efectivo, cashierId);
        payment.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return (ToCashierDto(payment), null);
    }

    public async Task<(string? Email, bool IsRefund, string? Error)> ResendPaymentReceiptAsync(
        Guid paymentId,
        Guid cashierId,
        string? email,
        CancellationToken cancellationToken = default)
    {
        var payment = await PaymentQuery().FirstOrDefaultAsync(
            x => x.Id == paymentId, cancellationToken);
        if (payment is null) return (null, false, "Pago no encontrado.");
        if (payment.Status != PaymentStatus.Pagado || string.IsNullOrWhiteSpace(payment.ReceiptNumber))
            return (null, false, "La constancia solo puede reenviarse cuando el pago está confirmado.");

        var recipient = string.IsNullOrWhiteSpace(email)
            ? payment.Appointment.Patient.Email.Trim()
            : email.Trim();
        if (recipient.Length > 200 || !MailAddress.TryCreate(recipient, out _))
            return (null, false, "Ingresa un correo destinatario válido.");

        var isRefund = payment.Refund?.Status == PaymentRefundStatus.Completado;
        if (isRefund)
        {
            var notificationType = $"PaymentRefundConfirmationResend-{Guid.NewGuid().ToString("N")[..12]}";
            db.NotificationOutbox.Add(BuildRefundNotification(
                payment, payment.Refund!, recipient, notificationType));
        }
        else
        {
            var attempt = payment.Channel == PaymentChannel.Efectivo
                ? null
                : payment.Attempts
                    .Where(x => x.Status == PaymentAttemptStatus.Capturado)
                    .OrderByDescending(x => x.AttemptNumber)
                    .FirstOrDefault();
            var notificationType = $"PaymentConfirmationReceiptResend-{Guid.NewGuid().ToString("N")[..12]}";
            db.NotificationOutbox.Add(BuildPaymentReceiptNotification(
                payment, attempt, recipient, notificationType));
        }
        db.AppointmentAuditLogs.Add(new AppointmentAuditLog
        {
            AppointmentId = payment.AppointmentId,
            PatientId = payment.Appointment.PatientId,
            EventType = isRefund ? "PaymentRefundReceiptResent" : "PaymentReceiptResent",
            PreviousSlotId = payment.Appointment.SlotId,
            Details =
                $"Caja solicitó el reenvío de la constancia " +
                $"{(isRefund ? payment.Refund!.RefundNumber : payment.ReceiptNumber)} " +
                $"al correo {recipient}. Usuario de Caja: {cashierId}."
        });

        await db.SaveChangesAsync(cancellationToken);
        return (recipient, isRefund, null);
    }

    public async Task<(CashierPaymentDto? Payment, string? Error)> RefundPaymentAsync(
        Guid paymentId,
        Guid cashierId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var normalizedReason = reason?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedReason))
            return (null, "Ingresa el motivo del extorno.");
        if (normalizedReason.Length > 500)
            return (null, "El motivo del extorno no puede superar 500 caracteres.");

        var payment = await PaymentQuery().FirstOrDefaultAsync(x => x.Id == paymentId, cancellationToken);
        if (payment is null) return (null, "Pago no encontrado.");
        if (payment.Status != PaymentStatus.Pagado)
            return (null, "Solo se puede extornar un pago confirmado.");
        if (payment.Refund?.Status == PaymentRefundStatus.Completado)
            return (ToCashierDto(payment), "Este pago ya fue extornado.");
        if (payment.Refund?.Status == PaymentRefundStatus.Pendiente)
            return (ToCashierDto(payment), "La devolución todavía está siendo procesada.");

        var refund = payment.Refund ?? new PaymentRefund
        {
            Payment = payment,
            PaymentId = payment.Id,
            RefundNumber = $"EXT-{PeruClock.Now:yyyy}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            Amount = payment.Amount,
            Currency = payment.Currency,
            RequestedByCashierId = cashierId
        };
        refund.Reason = normalizedReason;
        refund.Status = PaymentRefundStatus.Pendiente;
        refund.FailureReason = null;
        refund.CompletedAt = null;
        if (payment.Refund is null)
        {
            payment.Refund = refund;
            db.PaymentRefunds.Add(refund);
        }

        if (payment.Channel == PaymentChannel.Efectivo)
        {
            CompleteRefund(payment, refund);
            await db.SaveChangesAsync(cancellationToken);
            return (ToCashierDto(payment), null);
        }

        var attempt = payment.Attempts
            .Where(x => x.Status == PaymentAttemptStatus.Capturado && !string.IsNullOrWhiteSpace(x.CaptureId))
            .OrderByDescending(x => x.AttemptNumber)
            .FirstOrDefault();
        if (attempt is null)
        {
            refund.Status = PaymentRefundStatus.Fallido;
            refund.FailureReason = "No se encontró la captura original de PayPal.";
            await db.SaveChangesAsync(cancellationToken);
            return (ToCashierDto(payment), refund.FailureReason);
        }

        refund.ProviderAmount = attempt.ChargedAmount;
        refund.ProviderCurrency = attempt.ChargedCurrency;
        try
        {
            var result = await payPal.RefundCaptureAsync(
                attempt.CaptureId!, $"refund-{refund.Id:N}", cancellationToken);
            refund.ProviderRefundId = string.IsNullOrWhiteSpace(result.RefundId) ? null : result.RefundId;
            refund.ProviderAmount = result.Amount ?? refund.ProviderAmount;
            refund.ProviderCurrency = result.Currency ?? refund.ProviderCurrency;

            if (string.Equals(result.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
                CompleteRefund(payment, refund);
            else if (!string.Equals(result.Status, "PENDING", StringComparison.OrdinalIgnoreCase))
            {
                refund.Status = PaymentRefundStatus.Fallido;
                refund.FailureReason = $"PayPal informó el estado {result.Status} para la devolución.";
            }
        }
        catch (PayPalGatewayException exception)
        {
            refund.Status = PaymentRefundStatus.Fallido;
            refund.FailureReason = GatewayMessage(exception);
        }

        await db.SaveChangesAsync(cancellationToken);
        return refund.Status == PaymentRefundStatus.Fallido
            ? (ToCashierDto(payment), refund.FailureReason)
            : (ToCashierDto(payment), null);
    }

    public async Task<(CashierPaymentDto? Payment, string? Error)> VerifyPayPalAsync(
        Guid paymentId,
        CancellationToken cancellationToken = default)
    {
        var payment = await PaymentQuery().FirstOrDefaultAsync(x => x.Id == paymentId, cancellationToken);
        if (payment is null) return (null, "Pago no encontrado.");
        if (payment.Status == PaymentStatus.Pagado) return (ToCashierDto(payment), null);

        var attempt = payment.Attempts.OrderByDescending(x => x.AttemptNumber).FirstOrDefault();
        if (attempt is null) return (null, "Este pago todavía no tiene una orden de PayPal.");

        PayPalOrderResult result;
        try
        {
            result = await payPal.GetOrderAsync(attempt.ProviderOrderId, cancellationToken);
        }
        catch (PayPalGatewayException exception)
        {
            payment.Status = PaymentStatus.Fallido;
            payment.FailureReason = GatewayMessage(exception);
            payment.UpdatedAt = PeruClock.Now;
            await db.SaveChangesAsync(cancellationToken);
            return (ToCashierDto(payment), payment.FailureReason);
        }

        if (string.Equals(result.Status, "APPROVED", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                result = await payPal.CaptureOrderAsync(
                    attempt.ProviderOrderId,
                    $"capture-{attempt.Id:N}",
                    cancellationToken);
            }
            catch (PayPalGatewayException exception)
            {
                await MarkFailedAsync(attempt, GatewayMessage(exception), cancellationToken);
                return (ToCashierDto(payment), payment.FailureReason);
            }
        }

        if (string.Equals(result.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
        {
            var validationError = ValidateCompletedPayment(attempt, result);
            if (validationError is not null)
            {
                await MarkFailedAsync(attempt, validationError, cancellationToken);
                return (ToCashierDto(payment), validationError);
            }

            ApplyFundingSource(attempt, result.FundingSource);
            MarkPaid(payment, attempt, result.CaptureId!, PaymentMethod.PayPal, null);
        }
        else if (string.Equals(result.Status, "VOIDED", StringComparison.OrdinalIgnoreCase))
        {
            attempt.Status = PaymentAttemptStatus.Fallido;
            attempt.FailureReason = "PayPal informó que la orden fue anulada.";
            attempt.CompletedAt = PeruClock.Now;
            payment.Status = PaymentStatus.Fallido;
            payment.FailureReason = attempt.FailureReason;
            payment.UpdatedAt = PeruClock.Now;
        }
        else
        {
            payment.Status = PaymentStatus.EnProceso;
            payment.FailureReason = null;
            payment.UpdatedAt = PeruClock.Now;
        }

        await db.SaveChangesAsync(cancellationToken);
        return (ToCashierDto(payment), null);
    }

    private async Task<(PayPalLinkDto? Link, string? Error)> CreatePayPalLinkAsync(
        Payment payment,
        CancellationToken cancellationToken)
    {
        var (attempt, error) = await CreatePayPalOrderAsync(
            payment, true, PaymentChannel.PayPal, cancellationToken);
        return attempt is null
            ? (null, error)
            : (new PayPalLinkDto(
                payment.Id,
                attempt.ProviderOrderId,
                attempt.ApprovalUrl,
                payment.Status.ToString(),
                attempt.ChargedAmount,
                attempt.ChargedCurrency), null);
    }

    private async Task<(PaymentAttempt? Attempt, string? Error)> CreatePayPalOrderAsync(
        Payment payment,
        bool redirectFlow,
        PaymentChannel channel,
        CancellationToken cancellationToken)
    {
        if (!CanPay(payment)) return (null, "Esta cita no admite un pago en este momento.");
        if (payment.Status == PaymentStatus.Pagado) return (null, "La cita ya está pagada.");

        var (chargedAmount, chargedCurrency, exchangeRate, conversionError) = PayPalCharge(payment, settings);
        if (conversionError is not null)
        {
            payment.Status = PaymentStatus.Fallido;
            payment.FailureReason = conversionError;
            payment.UpdatedAt = PeruClock.Now;
            await db.SaveChangesAsync(cancellationToken);
            return (null, conversionError);
        }

        var attemptNumber = payment.Attempts.Count == 0
            ? 1
            : payment.Attempts.Max(x => x.AttemptNumber) + 1;
        var attemptId = Guid.NewGuid();
        var frontendUrl = (configuration["App:FrontendUrl"] ?? "http://localhost:4200").TrimEnd('/');
        var returnUrl = redirectFlow ? $"{frontendUrl}/app/payments/paypal-return" : null;
        var cancelUrl = redirectFlow ? $"{frontendUrl}/app/payments/paypal-return?cancelled=true" : null;
        PayPalOrderResult order;
        try
        {
            order = await payPal.CreateOrderAsync(
                chargedAmount,
                chargedCurrency,
                payment.Id.ToString("N"),
                $"Cita {payment.Appointment.Code} - {payment.Appointment.Slot.Professional.Specialty.Name}",
                returnUrl,
                cancelUrl,
                $"payment-{attemptId:N}",
                cancellationToken);
        }
        catch (PayPalGatewayException exception)
        {
            payment.Status = PaymentStatus.Fallido;
            payment.FailureReason = GatewayMessage(exception);
            payment.UpdatedAt = PeruClock.Now;
            await db.SaveChangesAsync(cancellationToken);
            return (null, payment.FailureReason);
        }

        if (string.IsNullOrWhiteSpace(order.OrderId) ||
            (redirectFlow && string.IsNullOrWhiteSpace(order.ApprovalUrl)))
        {
            payment.Status = PaymentStatus.Fallido;
            payment.FailureReason = redirectFlow
                ? "PayPal no devolvió un enlace de aprobación válido."
                : "PayPal no devolvió un identificador de orden válido.";
            payment.UpdatedAt = PeruClock.Now;
            await db.SaveChangesAsync(cancellationToken);
            return (null, payment.FailureReason);
        }

        var now = PeruClock.Now;
        foreach (var current in payment.Attempts.Where(x => x.Status == PaymentAttemptStatus.Creado))
        {
            current.Status = PaymentAttemptStatus.Reemplazado;
            current.CompletedAt = now;
            current.FailureReason = "Se generó una nueva orden de PayPal.";
        }

        var attempt = new PaymentAttempt
        {
            Id = attemptId,
            Payment = payment,
            AttemptNumber = attemptNumber,
            ProviderOrderId = order.OrderId,
            ApprovalUrl = order.ApprovalUrl ?? string.Empty,
            ChargedAmount = chargedAmount,
            ChargedCurrency = chargedCurrency,
            ExchangeRate = exchangeRate,
            Status = PaymentAttemptStatus.Creado,
            Channel = channel,
            CreatedAt = now
        };
        payment.Attempts.Add(attempt);
        db.PaymentAttempts.Add(attempt);
        payment.Status = PaymentStatus.EnProceso;
        payment.Method = PaymentMethod.PayPal;
        payment.Channel = channel;
        payment.FailureReason = null;
        payment.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        return (attempt, null);
    }

    private async Task EnsureConfirmedPaymentsAsync(CancellationToken cancellationToken)
    {
        var missing = await db.Appointments
            .Include(x => x.Slot).ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty)
            .Where(x => x.Status == AppointmentStatus.Confirmada &&
                        x.AttendanceStatus == AttendanceConfirmationStatus.Confirmada &&
                        x.Payment == null)
            .ToListAsync(cancellationToken);
        if (missing.Count == 0) return;

        foreach (var appointment in missing)
        {
            var payment = new Payment
            {
                AppointmentId = appointment.Id,
                Amount = appointment.Slot.Professional.Specialty.Price,
                Currency = settings.LocalCurrency.ToUpperInvariant()
            };
            appointment.Payment = payment;
            db.Payments.Add(payment);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private IQueryable<Appointment> PatientAppointmentQuery(Guid patientId, Guid appointmentId) =>
        db.Appointments
            .Include(x => x.Patient)
            .Include(x => x.Slot).ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty)
            .Include(x => x.Payment).ThenInclude(x => x!.Attempts)
            .Where(x => x.Id == appointmentId && x.PatientId == patientId);

    private IQueryable<Payment> PaymentQuery() =>
        db.Payments
            .Include(x => x.Attempts)
            .Include(x => x.Refund)
            .Include(x => x.Appointment).ThenInclude(x => x.Patient)
            .Include(x => x.Appointment).ThenInclude(x => x.Slot).ThenInclude(x => x.Professional).ThenInclude(x => x.Specialty);

    private void CompleteRefund(Payment payment, PaymentRefund refund)
    {
        if (refund.Status == PaymentRefundStatus.Completado) return;

        var now = PeruClock.Now;
        refund.Status = PaymentRefundStatus.Completado;
        refund.CompletedAt = now;
        refund.FailureReason = null;
        payment.Appointment.AttendanceStatus = AttendanceConfirmationStatus.NoAsistira;
        payment.Appointment.AttendanceRespondedAt = now;
        payment.Appointment.UpdatedAt = now;

        db.AppointmentAuditLogs.Add(new AppointmentAuditLog
        {
            Appointment = payment.Appointment,
            PatientId = payment.Appointment.PatientId,
            EventType = "PaymentRefunded",
            PreviousSlotId = payment.Appointment.SlotId,
            Details = $"Se completó el extorno {refund.RefundNumber} por {refund.Currency} " +
                      $"{refund.Amount:0.00}. Motivo: {refund.Reason}"
        });
        db.NotificationOutbox.Add(BuildRefundNotification(payment, refund));
    }

    private static NotificationOutbox BuildRefundNotification(
        Payment payment,
        PaymentRefund refund,
        string? recipientEmail = null,
        string notificationType = "PaymentRefundConfirmation")
    {
        var appointment = payment.Appointment;
        var providerAmount = refund.ProviderAmount.HasValue
            ? $"<tr><td>Devuelto por PayPal</td><td><b>{Html(refund.ProviderCurrency)} " +
              $"{refund.ProviderAmount.Value.ToString("0.00", CultureInfo.InvariantCulture)}</b></td></tr>"
            : string.Empty;
        return new NotificationOutbox
        {
            RecipientUserId = appointment.PatientId,
            RelatedAppointmentId = appointment.Id,
            RecipientEmail = recipientEmail ?? appointment.Patient.Email,
            Type = notificationType,
            Subject = $"Devolución confirmada - {appointment.Code}",
            Body =
                $"<div style=\"font-family:Arial,sans-serif;max-width:620px;color:#243447\">" +
                $"<div style=\"background:#8b2c2c;color:white;padding:18px;border-radius:10px 10px 0 0\">" +
                $"<b>GESTIÓN SALUD</b><br><span style=\"font-size:20px\">Constancia de devolución</span></div>" +
                $"<div style=\"border:1px solid #d9e2e8;padding:18px;border-radius:0 0 10px 10px\">" +
                $"<p>Hola <b>{Html(appointment.Patient.FullName)}</b>,</p>" +
                $"<p>La devolución de tu pago fue completada y registramos que no asistirás a la cita.</p>" +
                $"<table cellpadding=\"7\" style=\"width:100%;background:#f5f8fa;border-radius:8px\">" +
                $"<tr><td>Extorno</td><td><b>{Html(refund.RefundNumber)}</b></td></tr>" +
                $"<tr><td>Constancia original</td><td>{Html(payment.ReceiptNumber)}</td></tr>" +
                $"<tr><td>Código de cita</td><td><b>{Html(appointment.Code)}</b></td></tr>" +
                $"<tr><td>Importe devuelto</td><td><b>{Html(refund.Currency)} " +
                $"{refund.Amount.ToString("0.00", CultureInfo.InvariantCulture)}</b></td></tr>" + providerAmount +
                $"<tr><td>Motivo</td><td>{Html(refund.Reason)}</td></tr>" +
                $"<tr><td>Fecha</td><td>{refund.CompletedAt:dd/MM/yyyy HH:mm}</td></tr></table>" +
                $"<p style=\"background:#fff0f0;color:#8b2c2c;padding:10px;border-radius:8px;text-align:center\">" +
                $"<b>DEVOLUCIÓN COMPLETADA · ASISTENCIA CANCELADA</b></p>" +
                $"<p style=\"font-size:12px;color:#667085\">Constancia interna para fines de demostración; " +
                $"no constituye una nota de crédito electrónica SUNAT.</p></div></div>"
        };
    }

    private void MarkPaid(
        Payment payment,
        PaymentAttempt? attempt,
        string? captureId,
        PaymentMethod method,
        Guid? cashierId)
    {
        var now = PeruClock.Now;
        if (attempt is not null)
        {
            attempt.Status = PaymentAttemptStatus.Capturado;
            attempt.CaptureId = captureId;
            attempt.CompletedAt = now;
            attempt.FailureReason = null;
        }

        payment.Status = PaymentStatus.Pagado;
        payment.Method = method;
        payment.Channel = method == PaymentMethod.Efectivo
            ? PaymentChannel.Efectivo
            : attempt?.Channel ?? PaymentChannel.PayPal;
        payment.RegisteredByCashierId = cashierId;
        payment.PaidAt = now;
        payment.UpdatedAt = now;
        payment.FailureReason = null;
        payment.ReceiptNumber ??= $"PAG-{now:yyyy}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

        var appointment = payment.Appointment;
        if (appointment.AttendanceStatus != AttendanceConfirmationStatus.Confirmada)
        {
            appointment.AttendanceStatus = AttendanceConfirmationStatus.Confirmada;
            appointment.AttendanceRespondedAt = now;
            appointment.UpdatedAt = now;
            db.AppointmentAuditLogs.Add(new AppointmentAuditLog
            {
                Appointment = appointment,
                PatientId = appointment.PatientId,
                EventType = "AttendanceConfirmed",
                PreviousSlotId = appointment.SlotId,
                Details = $"La asistencia a la cita {appointment.Code} se confirmó al acreditarse el pago."
            });
        }

        QueuePaymentConfirmationReceipt(payment, attempt);
    }

    private void QueuePaymentConfirmationReceipt(Payment payment, PaymentAttempt? attempt)
    {
        var appointment = payment.Appointment;
        const string notificationType = "PaymentConfirmationReceipt";
        if (db.NotificationOutbox.Local.Any(x =>
                x.RelatedAppointmentId == appointment.Id &&
                x.Type == notificationType))
            return;

        db.NotificationOutbox.Add(BuildPaymentReceiptNotification(
            payment,
            attempt,
            appointment.Patient.Email,
            notificationType));
    }

    private static NotificationOutbox BuildPaymentReceiptNotification(
        Payment payment,
        PaymentAttempt? attempt,
        string recipientEmail,
        string notificationType)
    {
        var appointment = payment.Appointment;
        var channel = payment.Channel switch
        {
            PaymentChannel.Tarjeta => "Tarjeta vía PayPal",
            PaymentChannel.PayPal => "Cuenta PayPal",
            PaymentChannel.Efectivo => "Efectivo",
            _ => payment.Method.ToString()
        };
        var chargedAmount = attempt is not null && payment.Channel != PaymentChannel.Efectivo
            ? $"<tr><td>Importe procesado por PayPal</td><td><b>{Html(attempt.ChargedCurrency)} " +
              $"{attempt.ChargedAmount.ToString("0.00", CultureInfo.InvariantCulture)}</b></td></tr>"
            : string.Empty;
        var paidAt = payment.PaidAt ?? PeruClock.Now;

        return new NotificationOutbox
        {
            RecipientUserId = appointment.PatientId,
            RelatedAppointmentId = appointment.Id,
            RecipientEmail = recipientEmail,
            Type = notificationType,
            Subject = $"Pago confirmado y asistencia registrada - {appointment.Code}",
            Body =
                $"<div style=\"font-family:Arial,sans-serif;max-width:620px;color:#243447\">" +
                $"<div style=\"background:#0b6fa4;color:white;padding:18px;border-radius:10px 10px 0 0\">" +
                $"<b>GESTIÓN SALUD</b><br><span style=\"font-size:20px\">Constancia de pago</span></div>" +
                $"<div style=\"border:1px solid #d9e2e8;padding:18px;border-radius:0 0 10px 10px\">" +
                $"<p>Hola <b>{Html(appointment.Patient.FullName)}</b>,</p>" +
                $"<p>Hemos recibido correctamente tu pago y tu asistencia quedó confirmada.</p>" +
                $"<table cellpadding=\"7\" style=\"width:100%;background:#f5f8fa;border-radius:8px\">" +
                $"<tr><td>Constancia</td><td><b>{Html(payment.ReceiptNumber)}</b></td></tr>" +
                $"<tr><td>Código de cita</td><td><b>{Html(appointment.Code)}</b></td></tr>" +
                $"<tr><td>Especialidad</td><td>{Html(appointment.Slot.Professional.Specialty.Name)}</td></tr>" +
                $"<tr><td>Profesional</td><td>{Html(appointment.Slot.Professional.FullName)}</td></tr>" +
                $"<tr><td>Fecha de cita</td><td>{appointment.Slot.StartAt:dd/MM/yyyy HH:mm}</td></tr>" +
                $"<tr><td>Consultorio</td><td>{Html(appointment.Slot.Professional.Office)}</td></tr>" +
                $"<tr><td>Importe</td><td><b>{Html(payment.Currency)} " +
                $"{payment.Amount.ToString("0.00", CultureInfo.InvariantCulture)}</b></td></tr>" +
                $"<tr><td>Medio de pago</td><td>{Html(channel)}</td></tr>" + chargedAmount +
                $"<tr><td>Fecha de pago</td><td>{paidAt:dd/MM/yyyy HH:mm}</td></tr></table>" +
                $"<p style=\"background:#eaf7ef;color:#16794b;padding:10px;border-radius:8px;text-align:center\">" +
                $"<b>ASISTENCIA CONFIRMADA</b></p>" +
                $"<p style=\"font-size:12px;color:#667085\">Constancia interna para fines de demostración; " +
                $"no constituye una boleta de venta electrónica SUNAT.</p></div></div>"
        };
    }

    private static string Html(string? value)
    {
        var encoded = WebUtility.HtmlEncode(value ?? string.Empty);
        return encoded.Length <= 120 ? encoded : encoded[..120] + "…";
    }

    private static void ApplyFundingSource(PaymentAttempt attempt, string? fundingSource)
    {
        if (Enum.TryParse<PaymentChannel>(fundingSource, true, out var channel) &&
            channel is PaymentChannel.PayPal or PaymentChannel.Tarjeta)
        {
            attempt.Channel = channel;
        }
    }

    private async Task MarkFailedAsync(
        PaymentAttempt attempt,
        string reason,
        CancellationToken cancellationToken)
    {
        var now = PeruClock.Now;
        attempt.Status = PaymentAttemptStatus.Fallido;
        attempt.FailureReason = reason;
        attempt.CompletedAt = now;
        attempt.Payment.Status = PaymentStatus.Fallido;
        attempt.Payment.FailureReason = reason;
        attempt.Payment.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string? ValidateCompletedPayment(PaymentAttempt attempt, PayPalOrderResult result)
    {
        if (!string.Equals(result.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
            return $"PayPal informó el estado {result.Status}; el pago todavía no está completado.";
        if (string.IsNullOrWhiteSpace(result.CaptureId))
            return "PayPal indicó que la orden terminó, pero no devolvió el identificador de captura.";
        if (result.CapturedAmount != attempt.ChargedAmount ||
            !string.Equals(result.CapturedCurrency, attempt.ChargedCurrency, StringComparison.OrdinalIgnoreCase))
            return "El monto o la moneda confirmados por PayPal no coinciden con la cita.";
        return null;
    }

    private static (decimal Amount, string Currency, decimal ExchangeRate, string? Error) PayPalCharge(
        Payment payment,
        PayPalOptions options)
    {
        var localCurrency = payment.Currency.ToUpperInvariant();
        var chargeCurrency = options.Currency.ToUpperInvariant();
        if (string.Equals(localCurrency, chargeCurrency, StringComparison.OrdinalIgnoreCase))
            return (payment.Amount, chargeCurrency, 1m, null);

        if (!string.Equals(localCurrency, "PEN", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(chargeCurrency, "USD", StringComparison.OrdinalIgnoreCase))
            return (0m, chargeCurrency, 0m, $"No existe una conversión configurada de {localCurrency} a {chargeCurrency}.");

        if (options.PenPerUsd <= 0)
            return (0m, chargeCurrency, 0m, "El tipo de cambio de soles a dólares no es válido.");

        var amount = decimal.Round(payment.Amount / options.PenPerUsd, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
            return (0m, chargeCurrency, options.PenPerUsd, "El importe convertido para PayPal no es válido.");

        return (amount, chargeCurrency, options.PenPerUsd, null);
    }

    private string GatewayMessage(PayPalGatewayException exception)
    {
        logger.LogWarning(exception, "La operación de PayPal falló. DebugId: {DebugId}", exception.DebugId);
        if (exception.Message.StartsWith("PayPal Sandbox aún", StringComparison.Ordinal)) return exception.Message;
        return string.IsNullOrWhiteSpace(exception.DebugId)
            ? "PayPal no pudo procesar la operación. Intenta nuevamente o comunícate con Caja."
            : $"PayPal no pudo procesar la operación (referencia {exception.DebugId}).";
    }

    private static string? RelatedOrderId(JsonElement resource)
    {
        if (!resource.TryGetProperty("supplementary_data", out var supplementaryData) ||
            !supplementaryData.TryGetProperty("related_ids", out var relatedIds))
            return null;

        return JsonString(relatedIds, "order_id");
    }

    private static string? RelatedCaptureId(JsonElement resource)
    {
        if (resource.TryGetProperty("supplementary_data", out var supplementaryData) &&
            supplementaryData.TryGetProperty("related_ids", out var relatedIds))
            return JsonString(relatedIds, "capture_id");

        if (resource.TryGetProperty("links", out var links) && links.ValueKind == JsonValueKind.Array)
        {
            foreach (var link in links.EnumerateArray())
            {
                if (!string.Equals(JsonString(link, "rel"), "up", StringComparison.OrdinalIgnoreCase)) continue;
                var href = JsonString(link, "href");
                var marker = "/captures/";
                var position = href?.IndexOf(marker, StringComparison.OrdinalIgnoreCase) ?? -1;
                if (position >= 0) return href![(position + marker.Length)..].Split('?', '/')[0];
            }
        }
        return null;
    }

    private static string? JsonString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool CanPay(Payment payment) =>
        payment.Appointment.Status == AppointmentStatus.Confirmada &&
        payment.Appointment.AttendanceStatus != AttendanceConfirmationStatus.NoAsistira &&
        payment.Appointment.Slot.StartAt > DateTimeOffset.UtcNow;

    public static PaymentSummaryDto ToSummary(Payment payment, PayPalOptions? options = null)
    {
        var latest = payment.Attempts.OrderByDescending(x => x.AttemptNumber).FirstOrDefault();
        var quote = latest is not null && latest.ChargedAmount > 0
            ? (latest.ChargedAmount, latest.ChargedCurrency, latest.ExchangeRate, (string?)null)
            : PayPalCharge(payment, options ?? new PayPalOptions());
        return new PaymentSummaryDto(
            payment.Id,
            payment.Status.ToString(),
            payment.Method.ToString(),
            payment.Channel.ToString(),
            payment.Amount,
            payment.Currency,
            quote.Item1,
            quote.Item2,
            quote.Item3,
            latest?.Status == PaymentAttemptStatus.Creado && !string.IsNullOrWhiteSpace(latest.ApprovalUrl)
                ? latest.ApprovalUrl
                : null,
            payment.ReceiptNumber,
            payment.FailureReason,
            payment.PaidAt,
            CanPay(payment) && payment.Status != PaymentStatus.Pagado);
    }

    private CashierPaymentDto ToCashierDto(Payment payment)
    {
        var latest = payment.Attempts.OrderByDescending(x => x.AttemptNumber).FirstOrDefault();
        var quote = latest is not null && latest.ChargedAmount > 0
            ? (latest.ChargedAmount, latest.ChargedCurrency, latest.ExchangeRate, (string?)null)
            : PayPalCharge(payment, settings);
        var appointment = payment.Appointment;
        return new CashierPaymentDto(
            payment.Id,
            appointment.Id,
            appointment.Code,
            appointment.Patient.FullName,
            appointment.Patient.Dni,
            appointment.Patient.Email,
            appointment.Slot.Professional.Specialty.Name,
            appointment.Slot.Professional.FullName,
            appointment.Slot.StartAt,
            payment.Amount,
            payment.Currency,
            quote.Item1,
            quote.Item2,
            quote.Item3,
            payment.Status.ToString(),
            payment.Method.ToString(),
            payment.Channel.ToString(),
            latest?.ProviderOrderId,
            latest?.Status == PaymentAttemptStatus.Creado && !string.IsNullOrWhiteSpace(latest.ApprovalUrl)
                ? latest.ApprovalUrl
                : null,
            payment.ReceiptNumber,
            payment.FailureReason,
            payment.PaidAt,
            payment.Refund?.Status.ToString(),
            payment.Refund?.RefundNumber,
            payment.Refund?.Reason,
            payment.Refund?.FailureReason,
            payment.Refund?.CompletedAt);
    }
}
