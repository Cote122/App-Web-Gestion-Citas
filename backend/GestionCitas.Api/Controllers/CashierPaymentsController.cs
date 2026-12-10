using System.Security.Claims;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Services.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/cashier/payments")]
[Authorize(Roles = "Caja")]
public class CashierPaymentsController(
    PaymentService payments,
    PaymentReportService reports) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPayments(
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        Ok(await payments.CashierPaymentsAsync(search, status, cancellationToken));

    [HttpGet("daily-summary")]
    public async Task<IActionResult> DailySummary(CancellationToken cancellationToken) =>
        Ok(await reports.CashierDailyAsync(
            CurrentUserId(), PaymentReportService.Today, cancellationToken));

    [HttpPost("{id:guid}/paypal-link")]
    public async Task<IActionResult> CreatePayPalLink(Guid id, CancellationToken cancellationToken)
    {
        var (link, error) = await payments.CreateCashierPayPalLinkAsync(id, cancellationToken);
        return link is null ? BadRequest(new { message = error }) : Ok(link);
    }

    [HttpPost("{id:guid}/verify")]
    public async Task<IActionResult> VerifyPayPal(Guid id, CancellationToken cancellationToken)
    {
        var (payment, error) = await payments.VerifyPayPalAsync(id, cancellationToken);
        return payment is null
            ? BadRequest(new { message = error })
            : error is null ? Ok(payment) : BadRequest(new { message = error, payment });
    }

    [HttpPost("{id:guid}/cash")]
    public async Task<IActionResult> RegisterCash(
        Guid id,
        RegisterCashPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var (payment, error) = await payments.RegisterCashAsync(
            id, CurrentUserId(), request.Notes, cancellationToken);
        return payment is null ? BadRequest(new { message = error }) : Ok(payment);
    }

    [HttpPost("{id:guid}/receipt-email")]
    public async Task<IActionResult> ResendReceiptEmail(
        Guid id,
        ResendPaymentReceiptRequest request,
        CancellationToken cancellationToken)
    {
        var (email, isRefund, error) = await payments.ResendPaymentReceiptAsync(
            id, CurrentUserId(), request.Email, cancellationToken);
        return email is null
            ? BadRequest(new { message = error })
            : Ok(new
            {
                message = isRefund
                    ? "La constancia de devolución fue agregada a la cola de correos."
                    : "La constancia de pago fue agregada a la cola de correos.",
                email,
                type = isRefund ? "Refund" : "Payment"
            });
    }

    [HttpPost("{id:guid}/refund")]
    public async Task<IActionResult> Refund(
        Guid id,
        RefundPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var (payment, error) = await payments.RefundPaymentAsync(
            id, CurrentUserId(), request.Reason, cancellationToken);
        return payment is null
            ? BadRequest(new { message = error })
            : error is null ? Ok(payment) : BadRequest(new { message = error, payment });
    }

    private Guid CurrentUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
