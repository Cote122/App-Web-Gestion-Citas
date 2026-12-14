using System.Security.Claims;
using GestionCitas.Api.Dtos;
using GestionCitas.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestionCitas.Api.Controllers;

[ApiController]
[Route("api/follow-up-plans")]
[Authorize]
public sealed class FollowUpPlansController(
    FollowUpPlanService followUpPlanService) : ControllerBase
{
    [HttpGet("appointment/{appointmentId:guid}")]
    [Authorize(Roles = "Profesional")]
    public async Task<IActionResult> GetForProfessional(
        Guid appointmentId,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        var result = await followUpPlanService.GetForProfessionalAsync(
            userId,
            appointmentId,
            cancellationToken);

        if (result.Error != FollowUpPlanError.None)
            return ErrorResult(result.Error);

        return result.Plan is null ? NoContent() : Ok(result.Plan);
    }

    [HttpPut("appointment/{appointmentId:guid}")]
    [Authorize(Roles = "Profesional")]
    public async Task<IActionResult> Save(
        Guid appointmentId,
        [FromBody] SaveFollowUpPlanRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        var result = await followUpPlanService.SaveAsync(
            userId,
            appointmentId,
            request,
            cancellationToken);

        return result.Error == FollowUpPlanError.None
            ? Ok(result.Plan)
            : ErrorResult(result.Error);
    }

    [HttpGet("mine")]
    [Authorize(Roles = "Paciente")]
    public async Task<IActionResult> Mine(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
            return Unauthorized();

        return Ok(await followUpPlanService.GetVisibleForPatientAsync(
            userId,
            cancellationToken));
    }

    private IActionResult ErrorResult(FollowUpPlanError error) => error switch
    {
        FollowUpPlanError.AppointmentNotFound =>
            NotFound(new { message = "Cita no encontrada o no autorizada." }),
        FollowUpPlanError.InvalidAttention =>
            BadRequest(new { message = "Debe existir una atención válida y registrada para guardar el plan de seguimiento." }),
        FollowUpPlanError.ContentRequired =>
            BadRequest(new { message = "Ingresa el contenido del plan de seguimiento." }),
        FollowUpPlanError.ContentTooLong =>
            BadRequest(new { message = "El plan de seguimiento no puede superar los 2000 caracteres." }),
        FollowUpPlanError.InvalidControlDate =>
            BadRequest(new { message = "La fecha del próximo control no puede ser anterior a la fecha de atención." }),
        _ => StatusCode(StatusCodes.Status500InternalServerError)
    };

    private bool TryGetCurrentUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
}
