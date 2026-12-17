using HouseholdFarm.Api.Common.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HouseholdFarm.Api.Features.Notifications;

[ApiController]
[Route("api/notifications")]
[Authorize]
public sealed class NotificationsController(INotificationInboxService inbox) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<NotificationListItem>>> GetListAsync(
        [FromQuery] NotificationQuery query, CancellationToken ct) =>
        Ok(await inbox.GetListAsync(query, ct));

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken ct)
    {
        await inbox.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpGet("unread-count")]
    public async Task<ActionResult<NotificationSummaryResponse>> GetSummaryAsync(CancellationToken ct) =>
        Ok(await inbox.GetSummaryAsync(ct));

    [HttpPost("{id:guid}/mark-as-read")]
    public async Task<IActionResult> MarkAsReadAsync(Guid id, CancellationToken ct)
    {
        await inbox.MarkAsReadAsync(id, ct);
        return NoContent();
    }

    [HttpPost("mark-all-as-read")]
    public async Task<IActionResult> MarkAllAsReadAsync(CancellationToken ct)
    {
        await inbox.MarkAllAsReadAsync(ct);
        return NoContent();
    }
}
