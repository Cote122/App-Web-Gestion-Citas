using System.Security.Claims;
using GestionCitas.Api.Dtos.ProfessionalReports;
using GestionCitas.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/professional/reports/attentions")]
[Authorize(Roles = "Profesional")]
public sealed class ProfessionalReportsController(
    ProfessionalAttentionReportService reportService,
    ProfessionalAttentionReportExportService exportService) : ControllerBase
{
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet]
    public async Task<ActionResult<ProfessionalAttentionReportResponseDto>> Get(
        [FromQuery] DateOnly? startDate,
        [FromQuery] DateOnly? endDate,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetPeriod(startDate, endDate, out var start, out var end, out var validationError))
            return BadRequest(new { message = validationError });

        if (page < 1)
            return BadRequest(new { message = "La página debe ser mayor o igual a 1." });

        if (pageSize is < 1 or > 100)
            return BadRequest(new { message = "El tamaño de página debe estar entre 1 y 100." });

        if (!TryGetAuthenticatedUserId(out var userId))
            return Unauthorized();

        var result = await reportService.GetPageAsync(
            userId, start, end, page, pageSize, cancellationToken);

        return result is null ? Forbid() : Ok(result);
    }

    [HttpGet("export.xlsx")]
    public async Task<IActionResult> ExportExcel(
        [FromQuery] DateOnly? startDate,
        [FromQuery] DateOnly? endDate,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetPeriod(startDate, endDate, out var start, out var end, out var validationError))
            return BadRequest(new { message = validationError });

        if (!TryGetAuthenticatedUserId(out var userId))
            return Unauthorized();

        var report = await reportService.GetAllForExportAsync(userId, start, end, cancellationToken);
        if (report is null)
            return Forbid();

        var bytes = exportService.GenerateExcel(report);
        var fileName = $"reporte-atenciones-{start:yyyyMMdd}-{end:yyyyMMdd}.xlsx";
        return File(bytes, ExcelContentType, fileName);
    }

    private bool TryGetAuthenticatedUserId(out Guid userId)
    {
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
    }

    private static bool TryGetPeriod(
        DateOnly? startDate,
        DateOnly? endDate,
        out DateOnly start,
        out DateOnly end,
        out string error)
    {
        start = default;
        end = default;
        error = string.Empty;

        if (startDate is null || endDate is null)
        {
            error = "Debes indicar la fecha de inicio y la fecha de fin.";
            return false;
        }

        if (startDate.Value > endDate.Value)
        {
            error = "La fecha de inicio no puede ser posterior a la fecha de fin.";
            return false;
        }

        // Necesitamos calcular el límite exclusivo del día siguiente.
        if (endDate.Value == DateOnly.MaxValue)
        {
            error = "La fecha de fin no es válida.";
            return false;
        }

        start = startDate.Value;
        end = endDate.Value;
        return true;
    }
}
