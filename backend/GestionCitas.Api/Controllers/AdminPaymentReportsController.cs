using GestionCitas.Api.Services.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/admin/payment-reports")]
[Authorize(Roles = "Administrador")]
public class AdminPaymentReportsController(PaymentReportService reports) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetReport(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var end = to ?? PaymentReportService.Today;
        var start = from ?? end;
        if (start > end)
            return BadRequest(new { message = "La fecha inicial no puede ser posterior a la fecha final." });
        if (end.DayNumber - start.DayNumber > 370)
            return BadRequest(new { message = "El reporte admite un rango máximo de 371 días." });

        return Ok(await reports.AdminReportAsync(start, end, cancellationToken));
    }
}
