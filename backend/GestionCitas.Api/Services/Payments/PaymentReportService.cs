using GestionCitas.Api.Common;
using GestionCitas.Api.Data;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCitas.Api.Services.Payments;

public class PaymentReportService(AppDbContext db)
{
    private static readonly TimeSpan PeruOffset = TimeSpan.FromHours(-5);
    public static DateOnly Today => DateOnly.FromDateTime(PeruClock.Now.DateTime);

    public async Task<CashierDailySummaryDto> CashierDailyAsync(Guid cashierId, DateOnly date,
        CancellationToken cancellationToken = default)
    {
        var (from, to) = Bounds(date, date);
        var payments = await PaidRows(from, to).ToListAsync(cancellationToken);
        var refunds = await RefundRows(from, to).ToListAsync(cancellationToken);
        var gross = payments.Sum(x => x.Amount);
        var refundTotal = refunds.Sum(x => x.Amount);
        var cashGross = payments.Where(x => x.Channel == PaymentChannel.Efectivo).Sum(x => x.Amount);
        var cashRefund = refunds.Where(x => x.Channel == PaymentChannel.Efectivo).Sum(x => x.Amount);
        var ownGross = payments.Where(x => x.Channel == PaymentChannel.Efectivo && x.CashierId == cashierId).Sum(x => x.Amount);
        var ownRefund = refunds.Where(x => x.Channel == PaymentChannel.Efectivo && x.CashierId == cashierId).Sum(x => x.Amount);

        return new CashierDailySummaryDto(
            date,
            payments.Select(x => x.Currency).Concat(refunds.Select(x => x.Currency)).FirstOrDefault() ?? "PEN",
            payments.Count, gross, cashGross, ownGross - ownRefund,
            payments.Where(x => x.Channel == PaymentChannel.PayPal).Sum(x => x.Amount),
            payments.Where(x => x.Channel == PaymentChannel.Tarjeta).Sum(x => x.Amount),
            refundTotal, gross - refundTotal, cashRefund);
    }

    public async Task<AdminPaymentReportDto> AdminReportAsync(DateOnly fromDate, DateOnly toDate,
        CancellationToken cancellationToken = default)
    {
        var (from, to) = Bounds(fromDate, toDate);
        var payments = await PaidRows(from, to).ToListAsync(cancellationToken);
        var refunds = await RefundRows(from, to).ToListAsync(cancellationToken);
        var currency = payments.Select(x => x.Currency).Concat(refunds.Select(x => x.Currency)).FirstOrDefault() ?? "PEN";

        var channels = new[] { PaymentChannel.Efectivo, PaymentChannel.PayPal, PaymentChannel.Tarjeta };
        var byChannel = channels.Select(channel =>
        {
            var gross = payments.Where(x => x.Channel == channel).Sum(x => x.Amount);
            var refunded = refunds.Where(x => x.Channel == channel).Sum(x => x.Amount);
            return new PaymentChannelSummaryDto(channel.ToString(), payments.Count(x => x.Channel == channel),
                gross, refunded, gross - refunded);
        }).ToList();

        var dates = payments.Select(x => LocalDate(x.OccurredAt))
            .Concat(refunds.Select(x => LocalDate(x.OccurredAt))).Distinct().OrderBy(x => x);
        var byDay = dates.Select(date =>
        {
            var dayPayments = payments.Where(x => LocalDate(x.OccurredAt) == date).ToList();
            var dayRefunds = refunds.Where(x => LocalDate(x.OccurredAt) == date).ToList();
            var gross = dayPayments.Sum(x => x.Amount);
            var refunded = dayRefunds.Sum(x => x.Amount);
            return new DailyRevenueDto(date, dayPayments.Count, gross,
                dayPayments.Where(x => x.Channel == PaymentChannel.Efectivo).Sum(x => x.Amount),
                dayPayments.Where(x => x.Channel == PaymentChannel.PayPal).Sum(x => x.Amount),
                dayPayments.Where(x => x.Channel == PaymentChannel.Tarjeta).Sum(x => x.Amount),
                refunded, gross - refunded);
        }).ToList();

        var cashierKeys = payments.Where(x => x.Channel == PaymentChannel.Efectivo && x.CashierId.HasValue)
            .Select(x => new CashierKey(x.CashierId!.Value, x.Cashier ?? "Caja"))
            .Concat(refunds.Where(x => x.Channel == PaymentChannel.Efectivo && x.CashierId.HasValue)
                .Select(x => new CashierKey(x.CashierId!.Value, x.Cashier ?? "Caja")))
            .Distinct().ToList();
        var cashByCashier = cashierKeys.Select(key =>
        {
            var paid = payments.Where(x => x.Channel == PaymentChannel.Efectivo && x.CashierId == key.Id).ToList();
            var returned = refunds.Where(x => x.Channel == PaymentChannel.Efectivo && x.CashierId == key.Id).ToList();
            var gross = paid.Sum(x => x.Amount);
            var refunded = returned.Sum(x => x.Amount);
            return new CashierRevenueDto(key.Id, key.Name, paid.Count, gross,
                returned.Count, refunded, gross - refunded);
        }).OrderByDescending(x => x.CashNetTotal).ToList();

        var refundEntities = await db.PaymentRefunds.AsNoTracking()
            .Include(x => x.Payment).ThenInclude(x => x.Appointment).ThenInclude(x => x.Patient)
            .Include(x => x.RequestedByCashier)
            .Where(x => x.RequestedAt >= from && x.RequestedAt < to)
            .OrderByDescending(x => x.RequestedAt)
            .ToListAsync(cancellationToken);
        var refundHistory = refundEntities.Select(x => new PaymentRefundHistoryDto(
            x.Id,
            x.RefundNumber,
            x.PaymentId,
            x.Payment.ReceiptNumber,
            x.Payment.AppointmentId,
            x.Payment.Appointment.Code,
            x.Payment.Appointment.Patient.FullName,
            x.Payment.Appointment.Patient.Dni,
            x.Amount,
            x.Currency,
            x.Payment.Channel.ToString(),
            x.Status.ToString(),
            x.Reason,
            x.FailureReason,
            x.ProviderRefundId,
            x.RequestedByCashierId,
            x.RequestedByCashier.FullName,
            x.RequestedAt,
            x.CompletedAt)).ToList();

        var total = payments.Sum(x => x.Amount);
        var refundTotal = refunds.Sum(x => x.Amount);
        return new AdminPaymentReportDto(fromDate, toDate, currency, payments.Count, total,
            refundTotal, total - refundTotal, byChannel, byDay, cashByCashier, refundHistory);
    }

    private IQueryable<PaymentReportRow> PaidRows(DateTimeOffset from, DateTimeOffset to) =>
        db.Payments.AsNoTracking()
            .Where(x => x.Status == PaymentStatus.Pagado && x.PaidAt.HasValue &&
                        x.PaidAt.Value >= from && x.PaidAt.Value < to)
            .Select(x => new PaymentReportRow(x.Amount, x.Currency, x.Channel, x.PaidAt!.Value,
                x.RegisteredByCashierId,
                x.RegisteredByCashier != null ? x.RegisteredByCashier.FullName : null));

    private IQueryable<PaymentReportRow> RefundRows(DateTimeOffset from, DateTimeOffset to) =>
        db.PaymentRefunds.AsNoTracking()
            .Where(x => x.Status == PaymentRefundStatus.Completado && x.CompletedAt.HasValue &&
                        x.CompletedAt.Value >= from && x.CompletedAt.Value < to)
            .Select(x => new PaymentReportRow(x.Amount, x.Currency, x.Payment.Channel, x.CompletedAt!.Value,
                x.RequestedByCashierId, x.RequestedByCashier.FullName));

    private static DateOnly LocalDate(DateTimeOffset value) => DateOnly.FromDateTime(value.ToOffset(PeruOffset).DateTime);

    private static (DateTimeOffset From, DateTimeOffset To) Bounds(DateOnly from, DateOnly to)
    {
        var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), PeruOffset);
        var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), PeruOffset);
        return (start, end);
    }

    private sealed record PaymentReportRow(decimal Amount, string Currency, PaymentChannel Channel,
        DateTimeOffset OccurredAt, Guid? CashierId, string? Cashier);
    private sealed record CashierKey(Guid Id, string Name);
}
