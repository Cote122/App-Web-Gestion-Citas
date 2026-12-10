using GestionCitas.Api.Services.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/paypal/webhook")]
[AllowAnonymous]
public class PayPalWebhooksController(
    PaymentService payments,
    ILogger<PayPalWebhooksController> logger) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        var headers = ReadHeaders();
        if (headers is null)
            return BadRequest(new { message = "Faltan cabeceras de seguridad de PayPal." });

        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(body))
            return BadRequest(new { message = "PayPal envió una notificación vacía." });

        try
        {
            var verified = await payments.ProcessPayPalWebhookAsync(headers, body, cancellationToken);
            if (!verified)
            {
                logger.LogWarning(
                    "Se rechazó un webhook de PayPal con firma inválida. TransmissionId: {TransmissionId}",
                    headers.TransmissionId);
                return Unauthorized(new { message = "La firma del webhook no es válida." });
            }

            return Ok();
        }
        catch (PayPalGatewayException exception)
        {
            logger.LogError(
                exception,
                "PayPal no pudo confirmar o procesar el webhook. TransmissionId: {TransmissionId}",
                headers.TransmissionId);
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { message = "No se pudo procesar temporalmente la notificación de PayPal." });
        }
    }

    private PayPalWebhookHeaders? ReadHeaders()
    {
        var transmissionId = Request.Headers["PAYPAL-TRANSMISSION-ID"].ToString();
        var transmissionTime = Request.Headers["PAYPAL-TRANSMISSION-TIME"].ToString();
        var certificateUrl = Request.Headers["PAYPAL-CERT-URL"].ToString();
        var authenticationAlgorithm = Request.Headers["PAYPAL-AUTH-ALGO"].ToString();
        var transmissionSignature = Request.Headers["PAYPAL-TRANSMISSION-SIG"].ToString();

        return new[]
        {
            transmissionId,
            transmissionTime,
            certificateUrl,
            authenticationAlgorithm,
            transmissionSignature
        }.Any(string.IsNullOrWhiteSpace)
            ? null
            : new PayPalWebhookHeaders(
                transmissionId,
                transmissionTime,
                certificateUrl,
                authenticationAlgorithm,
                transmissionSignature);
    }
}
