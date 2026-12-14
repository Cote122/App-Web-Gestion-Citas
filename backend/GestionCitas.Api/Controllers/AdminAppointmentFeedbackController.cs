using GestionCitas.Api.Dtos;
using GestionCitas.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/admin/appointment-feedback")]
[Authorize(Roles = "Administrador")]
public class AdminAppointmentFeedbackController(
    AppointmentFeedbackService feedbackService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] AdminAppointmentFeedbackQuery filter)
    {
        var validation = ValidateFilter(filter);

        if (validation is not null)
            return BadRequest(new { message = validation });

        return Ok(await feedbackService.GetAllAsync(filter));
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] AdminAppointmentFeedbackQuery filter)
    {
        var validation = ValidateFilter(filter);

        if (validation is not null)
            return BadRequest(new { message = validation });

        return Ok(await feedbackService.GetSummaryAsync(filter));
    }

    private static string? ValidateFilter(AdminAppointmentFeedbackQuery filter)
    {
        if (filter.From.HasValue &&
            filter.To.HasValue &&
            filter.From.Value > filter.To.Value)
        {
            return "La fecha inicial no puede ser posterior a la fecha final.";
        }

        if (filter.Rating.HasValue &&
            (filter.Rating.Value < 1 || filter.Rating.Value > 5))
        {
            return "La puntuación debe estar entre 1 y 5.";
        }

        return null;
    }
}