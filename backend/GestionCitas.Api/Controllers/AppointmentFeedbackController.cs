using System.Security.Claims;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/appointment-feedback")]
[Authorize(Roles = "Paciente")]
public class AppointmentFeedbackController(
    AppointmentFeedbackService feedbackService) : ControllerBase
{
    [HttpGet("mine")]
    public async Task<IActionResult> Mine()
    {
        return Ok(await feedbackService.MineAsync(CurrentUserId()));
    }

    [HttpPost("{appointmentId:guid}")]
    public async Task<IActionResult> Create(
        Guid appointmentId,
        CreateAppointmentFeedbackRequest request)
    {
        var result = await feedbackService.CreateAsync(
            CurrentUserId(),
            appointmentId,
            request
        );

        return result.Error switch
        {
            AppointmentFeedbackError.None =>
                Ok(result.Feedback),

            AppointmentFeedbackError.AppointmentNotFound =>
                NotFound(new { message = "Cita no encontrada o no te pertenece." }),

            AppointmentFeedbackError.AppointmentNotAttended =>
                BadRequest(new { message = "Solo puedes valorar citas que ya fueron atendidas." }),

            AppointmentFeedbackError.AlreadyExists =>
                Conflict(new { message = "Esta cita ya tiene una valoración registrada." }),

            AppointmentFeedbackError.InvalidRating =>
                BadRequest(new { message = "La puntuación debe estar entre 1 y 5." }),

            AppointmentFeedbackError.CommentTooLong =>
                BadRequest(new { message = "El comentario no puede superar los 1000 caracteres." }),

            _ => StatusCode(500)
        };
    }

    private Guid CurrentUserId() =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}