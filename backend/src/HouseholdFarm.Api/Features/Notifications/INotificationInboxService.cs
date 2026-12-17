using HouseholdFarm.Api.Common.Responses;

namespace HouseholdFarm.Api.Features.Notifications;

public interface INotificationInboxService
{
    Task<PagedResult<NotificationListItem>> GetListAsync(NotificationQuery query, CancellationToken ct);

    Task DeleteAsync(Guid id, CancellationToken ct);

    Task<NotificationSummaryResponse> GetSummaryAsync(CancellationToken ct);

    Task MarkAsReadAsync(Guid id, CancellationToken ct);

    Task MarkAllAsReadAsync(CancellationToken ct);
}
