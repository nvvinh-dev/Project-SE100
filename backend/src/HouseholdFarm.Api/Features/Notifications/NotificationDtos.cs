using HouseholdFarm.Api.Common.Responses;
using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Features.Notifications;

public sealed record NotificationQuery : PageQuery
{
    public NotificationType? Type { get; init; }

    public bool? IsRead { get; init; }
}

public sealed record NotificationListItem(
    Guid Id,
    NotificationType Type,
    Guid? TargetId,
    string Message,
    DateTime CreatedAt,
    DateTime? ReadAt);

public sealed record NotificationSummaryResponse(int UnreadCount, IReadOnlyList<NotificationListItem> Recent);
