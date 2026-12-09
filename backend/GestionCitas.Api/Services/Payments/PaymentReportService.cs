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

    public async Task<CashierDailySummaryDto> CashierDailyAsync(
        Guid cashierId,
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        var (from, to) = Bounds(date, date);
        var rows = await PaidRows(from, to).ToListAsync(cancellationToken);

        return new CashierDailySummaryDto(
            date,
            rows.Select(x => x.Currency).FirstOrDefault() ?? "PEN",
            rows.Count,
            rows.Sum(x => x.Amount),
            rows.Where(x => x.Channel == PaymentChannel.Efectivo).Sum(x => x.Amount),
            rows.Where(x => x.Channel == PaymentChannel.Efectivo && x.CashierId == cashierId).Sum(x => x.Amount),
            rows.Where(x => x.Channel == PaymentChannel.PayPal).Sum(x => x.Amount),
            rows.Where(x => x.Channel == PaymentChannel.Tarjeta).Sum(x => x.Amount));
    }

    public async Task<AdminPaymentReportDto> AdminReportAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken = default)
    {
        var (from, to) = Bounds(fromDate, toDate);
        var rows = await PaidRows(from, to).ToListAsync(cancellationToken);
        var currency = rows.Select(x => x.Currency).FirstOrDefault() ?? "PEN";

        var byChannel = new[]
        {
            PaymentChannel.Efectivo,
            PaymentChannel.PayPal,
            PaymentChannel.Tarjeta
        }.Select(channel => new PaymentChannelSummaryDto(
            channel.ToString(),
            rows.Count(x => x.Channel == channel),
            rows.Where(x => x.Channel == channel).Sum(x => x.Amount)))
        .ToList();

        var byDay = rows
            .GroupBy(x => DateOnly.FromDateTime(x.PaidAt.ToOffset(PeruOffset).DateTime))
            .OrderBy(x => x.Key)
            .Select(group => new DailyRevenueDto(
                group.Key,
                group.Count(),
                group.Sum(x => x.Amount),
                group.Where(x => x.Channel == PaymentChannel.Efectivo).Sum(x => x.Amount),
                group.Where(x => x.Channel == PaymentChannel.PayPal).Sum(x => x.Amount),
                group.Where(x => x.Channel == PaymentChannel.Tarjeta).Sum(x => x.Amount)))
            .ToList();

        var cashByCashier = rows
            .Where(x => x.Channel == PaymentChannel.Efectivo && x.CashierId.HasValue)
            .GroupBy(x => new { Id = x.CashierId!.Value, x.Cashier })
            .OrderByDescending(x => x.Sum(row => row.Amount))
            .Select(group => new CashierRevenueDto(
                group.Key.Id,
                group.Key.Cashier ?? "Caja",
                group.Count(),
                group.Sum(x => x.Amount)))
            .ToList();

        return new AdminPaymentReportDto(
            fromDate,
            toDate,
            currency,
            rows.Count,
            rows.Sum(x => x.Amount),
            byChannel,
            byDay,
            cashByCashier);
    }

    private IQueryable<PaymentReportRow> PaidRows(DateTimeOffset from, DateTimeOffset to) =>
        db.Payments.AsNoTracking()
            .Where(x => x.Status == PaymentStatus.Pagado &&
                        x.PaidAt.HasValue &&
                        x.PaidAt.Value >= from &&
                        x.PaidAt.Value < to)
            .Select(x => new PaymentReportRow(
                x.Amount,
                x.Currency,
                x.Channel,
                x.PaidAt!.Value,
                x.RegisteredByCashierId,
                x.RegisteredByCashier != null ? x.RegisteredByCashier.FullName : null));

    private static (DateTimeOffset From, DateTimeOffset To) Bounds(DateOnly from, DateOnly to)
    {
        var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), PeruOffset);
        var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), PeruOffset);
        return (start, end);
    }

    private sealed record PaymentReportRow(
        decimal Amount,
        string Currency,
        PaymentChannel Channel,
        DateTimeOffset PaidAt,
        Guid? CashierId,
        string? Cashier);
}
