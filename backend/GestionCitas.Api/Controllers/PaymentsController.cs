using System.Security.Claims;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Models;
using GestionCitas.Api.Services.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/payments")]
[Authorize(Roles = "Paciente")]
public class PaymentsController(PaymentService payments) : ControllerBase
{
    [HttpGet("paypal-checkout-configuration")]
    public async Task<IActionResult> PayPalCheckoutConfiguration(CancellationToken cancellationToken)
    {
        var (configuration, error) = await payments.GetPayPalCheckoutConfigurationAsync(cancellationToken);
        return configuration is null ? BadRequest(new { message = error }) : Ok(configuration);
    }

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

    [HttpPost("appointments/{appointmentId:guid}/paypal-order")]
    public async Task<IActionResult> CreatePayPalOrder(
        Guid appointmentId,
        CreatePayPalOrderRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<PaymentChannel>(request.Channel, true, out var channel))
            return BadRequest(new { message = "Selecciona PayPal o tarjeta como medio de pago." });

        var (order, error) = await payments.CreatePatientPayPalOrderAsync(
            CurrentUserId(), appointmentId, channel, cancellationToken);
        return order is null ? BadRequest(new { message = error }) : Ok(order);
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
