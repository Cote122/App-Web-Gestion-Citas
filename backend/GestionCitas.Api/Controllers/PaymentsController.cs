using System.Security.Claims;
using GestionCitas.Api.Services.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/payments")]
[Authorize(Roles = "Paciente")]
public class PaymentsController(PaymentService payments) : ControllerBase
{
    [HttpGet("appointments/{appointmentId:guid}")]
    public async Task<IActionResult> AppointmentPayment(
        Guid appointmentId,
        CancellationToken cancellationToken)
    {
        var (payment, error) = await payments.GetPatientPaymentAsync(
            CurrentUserId(), appointmentId, cancellationToken);
        return payment is null ? BadRequest(new { message = error }) : Ok(payment);
    }

    [HttpPost("appointments/{appointmentId:guid}/paypal-link")]
    public async Task<IActionResult> CreatePayPalLink(
        Guid appointmentId,
        CancellationToken cancellationToken)
    {
        var (link, error) = await payments.CreatePatientPayPalLinkAsync(
            CurrentUserId(), appointmentId, cancellationToken);
        return link is null ? BadRequest(new { message = error }) : Ok(link);
    }

    [HttpPost("paypal/{orderId}/capture")]
    public async Task<IActionResult> CapturePayPal(
        string orderId,
        CancellationToken cancellationToken)
    {
        var (payment, error) = await payments.CapturePatientPayPalAsync(
            CurrentUserId(), orderId, cancellationToken);
        return payment is null ? BadRequest(new { message = error }) : Ok(payment);
    }

    [HttpPost("paypal/{orderId}/cancel")]
    public async Task<IActionResult> CancelPayPal(
        string orderId,
        CancellationToken cancellationToken)
    {
        var (payment, error) = await payments.CancelPatientPayPalAsync(
            CurrentUserId(), orderId, cancellationToken);
        return payment is null ? BadRequest(new { message = error }) : Ok(payment);
    }

    private Guid CurrentUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
