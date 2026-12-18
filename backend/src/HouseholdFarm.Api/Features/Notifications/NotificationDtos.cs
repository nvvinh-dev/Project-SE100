using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Features.Notifications;

public sealed record NotificationListItem(
    Guid Id,
    NotificationType Type,
    Guid? TargetId,
    string Message,
    DateTime CreatedAt,
    DateTime? ReadAt);

public sealed record NotificationSummaryResponse(int UnreadCount, IReadOnlyList<NotificationListItem> Recent);
