namespace GestionCitas.Api.Dtos;

public record CashierDailySummaryDto(
    DateOnly Date,
    string Currency,
    int PaymentsCount,
    decimal ClinicTotal,
    decimal CashTotal,
    decimal OwnCashTotal,
    decimal PayPalTotal,
    decimal CardTotal,
    decimal RefundTotal,
    decimal NetTotal,
    decimal CashRefundTotal);

public record PaymentChannelSummaryDto(
    string Channel,
    int PaymentsCount,
    decimal Total,
    decimal RefundTotal,
    decimal NetTotal);

public record DailyRevenueDto(
    DateOnly Date,
    int PaymentsCount,
    decimal Total,
    decimal CashTotal,
    decimal PayPalTotal,
    decimal CardTotal,
    decimal RefundTotal,
    decimal NetTotal);

public record CashierRevenueDto(
    Guid CashierId,
    string Cashier,
    int PaymentsCount,
    decimal CashTotal,
    int RefundsCount,
    decimal CashRefundTotal,
    decimal CashNetTotal);

public record AdminPaymentReportDto(
    DateOnly From,
    DateOnly To,
    string Currency,
    int PaymentsCount,
    decimal Total,
    decimal RefundTotal,
    decimal NetTotal,
    IReadOnlyList<PaymentChannelSummaryDto> ByChannel,
    IReadOnlyList<DailyRevenueDto> ByDay,
    IReadOnlyList<CashierRevenueDto> CashByCashier);
