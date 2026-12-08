namespace GestionCitas.Api.Dtos;

public record PaymentSummaryDto(
    Guid Id,
    string Status,
    string Method,
    decimal Amount,
    string Currency,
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
    string Status,
    string Method,
    string? ProviderOrderId,
    string? ApprovalUrl,
    string? ReceiptNumber,
    string? FailureReason,
    DateTimeOffset? PaidAt);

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
    bool IsSandbox);

public record RegisterCashPaymentRequest(string? Notes);
