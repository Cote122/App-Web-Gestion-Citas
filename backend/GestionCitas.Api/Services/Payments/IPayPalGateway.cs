namespace GestionCitas.Api.Services.Payments;

public interface IPayPalGateway
{
    Task<string> CreateBrowserSafeClientTokenAsync(
        CancellationToken cancellationToken = default);

    Task<PayPalOrderResult> CreateOrderAsync(
        decimal amount,
        string currency,
        string referenceId,
        string description,
        string? returnUrl,
        string? cancelUrl,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<PayPalOrderResult> CaptureOrderAsync(
        string orderId,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<PayPalOrderResult> GetOrderAsync(
        string orderId,
        CancellationToken cancellationToken = default);

    Task<PayPalRefundResult> RefundCaptureAsync(
        string captureId,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<bool> VerifyWebhookSignatureAsync(
        PayPalWebhookHeaders headers,
        string webhookEventJson,
        CancellationToken cancellationToken = default);
}

public record PayPalWebhookHeaders(
    string TransmissionId,
    string TransmissionTime,
    string CertificateUrl,
    string AuthenticationAlgorithm,
    string TransmissionSignature);

public record PayPalOrderResult(
    string OrderId,
    string Status,
    string? ApprovalUrl,
    string? CaptureId,
    decimal? CapturedAmount,
    string? CapturedCurrency,
    string? FundingSource = null);

public record PayPalRefundResult(
    string RefundId,
    string Status,
    decimal? Amount,
    string? Currency);

public class PayPalGatewayException(string message, string? debugId = null, Exception? inner = null)
    : Exception(message, inner)
{
    public string? DebugId { get; } = debugId;
}
