using HouseholdFarm.Api.Common.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HouseholdFarm.Api.Features.Seasons;

[ApiController]
[Route("api/season-assignments")]
[Authorize]
public sealed class SeasonAssignmentsController(ISeasonAssignmentService assignmentService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<SeasonAssignmentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(IReadOnlyList<UserSeasonAssignmentResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult> GetListAsync(
        [FromQuery] Guid? seasonId,
        [FromQuery] Guid? userId,
        CancellationToken ct)
    {
        if (seasonId.HasValue == userId.HasValue)
        {
            throw new AppException(ErrorCodes.ValidationError, "Cần truyền đúng một trong hai tham số seasonId hoặc userId.");
        }

        if (userId.HasValue)
        {
            return Ok(await assignmentService.GetByUserAsync(userId.Value, ct));
        }

        return Ok(await assignmentService.GetListAsync(seasonId!.Value, ct));
    }

    [HttpPost]
    public async Task<ActionResult<SeasonAssignmentResponse>> AssignAsync(
        CreateSeasonAssignmentRequest request,
        CancellationToken ct)
    {
        var result = await assignmentService.AssignAsync(request, ct);
        return CreatedAtAction(nameof(GetListAsync), new { seasonId = result.SeasonId }, result);
    }

    [HttpPost("{id:guid}/unassign")]
    public async Task<IActionResult> UnassignAsync(
        Guid id,
        UnassignSeasonAssignmentRequest request,
        CancellationToken ct)
    {
        await assignmentService.UnassignAsync(id, request, ct);
        return Ok(new { success = true });
    }
}
