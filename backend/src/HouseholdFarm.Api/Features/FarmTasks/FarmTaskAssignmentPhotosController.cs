using HouseholdFarm.Api.Common.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HouseholdFarm.Api.Features.FarmTasks;

[ApiController]
[Authorize]
[Route("api/farm-task-assignment-photos")]
public sealed class FarmTaskAssignmentPhotosController(IFarmTaskAssignmentHistoryService history) : ControllerBase
{
    [HttpGet("{id:guid}/content")]
    public async Task<FileContentResult> GetContentAsync(Guid id, CancellationToken ct) =>
        this.Image(await history.GetPhotoAsync(id, ct));
}
