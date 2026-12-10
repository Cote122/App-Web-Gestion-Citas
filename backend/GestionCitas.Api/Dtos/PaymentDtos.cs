namespace GestionCitas.Api.Dtos;

public record PaymentSummaryDto(
    Guid Id,
    string Status,
    string Method,
    string Channel,
    decimal Amount,
    string Currency,
    decimal PayPalAmount,
    string PayPalCurrency,
    decimal ExchangeRate,
    string? ApprovalUrl,
    string? ReceiptNumber,
    string? FailureReason,
    DateTimeOffset? PaidAt,
    bool CanPay);

public record CashierPaymentDto(
    Guid Id,
    Guid AppointmentId,
    string AppointmentCode,
    string Patient,
    string PatientDni,
    string PatientEmail,
    string Specialty,
    string Professional,
    DateTimeOffset StartAt,
    decimal Amount,
    string Currency,
    decimal PayPalAmount,
    string PayPalCurrency,
    decimal ExchangeRate,
    string Status,
    string Method,
    string Channel,
    string? ProviderOrderId,
    string? ApprovalUrl,
    string? ReceiptNumber,
    string? FailureReason,
    DateTimeOffset? PaidAt,
    string? RefundStatus,
    string? RefundNumber,
    string? RefundReason,
    string? RefundFailureReason,
    DateTimeOffset? RefundedAt);

public record PayPalLinkDto(
    Guid PaymentId,
    string OrderId,
    string ApprovalUrl,
    string Status,
    decimal Amount,
    string Currency);

public record PayPalOrderDto(
    Guid PaymentId,
    string OrderId,
    string Status,
    decimal Amount,
    string Currency);

public record PayPalCheckoutConfigurationDto(
    string ClientToken,
    string Currency,
    decimal ExchangeRate,
    bool IsSandbox);

public record CreatePayPalOrderRequest(string? Channel);

public record RegisterCashPaymentRequest(string? Notes);

public record ResendPaymentReceiptRequest(string? Email);

public record RefundPaymentRequest(string? Reason);
