namespace GestionCitas.Api.Dtos;

public record CashierDailySummaryDto(
    DateOnly Date,
    string Currency,
    int PaymentsCount,
    decimal ClinicTotal,
    decimal CashTotal,
    decimal OwnCashTotal,
    decimal PayPalTotal,
    decimal CardTotal);

public record PaymentChannelSummaryDto(
    string Channel,
    int PaymentsCount,
    decimal Total);

public record DailyRevenueDto(
    DateOnly Date,
    int PaymentsCount,
    decimal Total,
    decimal CashTotal,
    decimal PayPalTotal,
    decimal CardTotal);

public record CashierRevenueDto(
    Guid CashierId,
    string Cashier,
    int PaymentsCount,
    decimal CashTotal);

public record AdminPaymentReportDto(
    DateOnly From,
    DateOnly To,
    string Currency,
    int PaymentsCount,
    decimal Total,
    IReadOnlyList<PaymentChannelSummaryDto> ByChannel,
    IReadOnlyList<DailyRevenueDto> ByDay,
    IReadOnlyList<CashierRevenueDto> CashByCashier);
