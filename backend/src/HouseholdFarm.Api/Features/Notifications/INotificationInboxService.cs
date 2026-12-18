namespace HouseholdFarm.Api.Features.Notifications;

public interface INotificationInboxService
{
    Task<NotificationSummaryResponse> GetSummaryAsync(CancellationToken ct);

    Task MarkAsReadAsync(Guid id, CancellationToken ct);

    Task MarkAllAsReadAsync(CancellationToken ct);
}
