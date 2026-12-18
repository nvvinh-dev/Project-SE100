using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HouseholdFarm.Api.Features.FarmTasks;

[ApiController]
[Authorize]
[Route("api/farm-task-assignments")]
public sealed class FarmTaskAssignmentsController(IFarmTaskAssignmentHistoryService history) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<FarmTaskAssignmentListItem>>> GetListAsync(
        [FromQuery, BindRequired] Guid farmTaskId, CancellationToken ct) =>
        Ok(await history.GetListAsync(farmTaskId, ct));
}
