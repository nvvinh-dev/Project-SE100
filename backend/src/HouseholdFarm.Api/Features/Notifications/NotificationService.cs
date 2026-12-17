using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Persistence;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Data.Configurations;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.Notifications;

public sealed class NotificationService(AppDbContext db, ICurrentUser currentUser) : INotificationService
{
    public async Task NotifyAssigneesAsync(Guid seasonId, NotificationType type, IReadOnlyList<AssigneeNotification> items, CancellationToken ct)
    {
        if (items.Count == 0)
        {
            return;
        }

        var audience = NotificationAudience.ForUsers(seasonId, items.Select(i => (Guid?)i.AssigneeId).ToArray());
        var recipients = (await ResolveRecipientsAsync(audience, ct)).ToHashSet();
        foreach (var item in items.Where(i => recipients.Contains(i.AssigneeId)))
        {
            var notification = new NotificationEvent(type, item.TaskId, item.Message, audience);
            Validate(notification);
            Add(notification, item.AssigneeId);
        }
    }

    private static void Validate(NotificationEvent notification)
    {
        if (string.IsNullOrWhiteSpace(notification.Message) || notification.Message.Length > NotificationConfiguration.MessageMaxLength)
        {
            throw new ArgumentException("Câu thông báo trống hoặc quá 500 ký tự.", nameof(notification));
        }

        if (notification.DedupKey is { Length: > NotificationConfiguration.DedupKeyMaxLength })
        {
            throw new ArgumentException("Khóa chống lặp quá 200 ký tự.", nameof(notification));
        }
    }

    public async Task<IReadOnlyList<Guid>> NotifyAsync(NotificationEvent notification, CancellationToken ct)
    {
        Validate(notification);
        var recipients = await ResolveRecipientsAsync(notification.Audience, ct);

        if (notification.DedupKey is { } dedupKey && recipients.Count > 0)
        {
            var notified = await db.Notifications
                .Where(n => n.DedupKey == dedupKey && recipients.Contains(n.RecipientId))
                .Select(n => n.RecipientId)
                .ToListAsync(ct);
            notified.AddRange(db.Notifications.Local
                .Where(n => n.DedupKey == dedupKey)
                .Select(n => n.RecipientId));
            recipients = recipients.Except(notified).ToList();
        }

        foreach (var recipientId in recipients)
        {
            Add(notification, recipientId);
        }

        return recipients;
    }

    private void Add(NotificationEvent notification, Guid recipientId) =>
        db.Notifications.Add(new Notification
        {
            RecipientId = recipientId,
            Type = notification.Type,
            TargetId = notification.TargetId,
            Message = notification.Message,
            ActorId = currentUser.IsAuthenticated ? currentUser.UserId : null,
            DedupKey = notification.DedupKey,
        });

    private async Task<List<Guid>> ResolveRecipientsAsync(NotificationAudience audience, CancellationToken ct)
    {
        // BR-NTF-02: xét quyền tại thời điểm tạo; bỏ người làm thao tác và tài khoản đang bị khóa.
        var actorId = currentUser.IsAuthenticated ? currentUser.UserId : (Guid?)null;
        var users = await db.Users
            .InCurrentHousehold(currentUser)
            .Where(u => !u.IsLocked && u.Id != actorId)
            .Select(u => new { u.Id, u.Role, u.CanManageStock })
            .ToListAsync(ct);
        if (users.Count == 0)
        {
            return [];
        }

        HashSet<Guid> assignedToSeason = audience.SeasonId is { } seasonId
            ? (await db.SeasonAssignments
                .Where(a => a.SeasonId == seasonId)
                .Select(a => a.UserId)
                .ToListAsync(ct)).ToHashSet()
            : [];

        bool InSeasonScope(Guid userId, UserRole role) =>
            audience.SeasonId is null || role == UserRole.Owner || assignedToSeason.Contains(userId);

        var recipients = new List<Guid>();
        foreach (var user in users)
        {
            var named = audience.Users.Contains(user.Id)
                && (!audience.UsersMustBeHouseholdRole || user.Role is UserRole.Owner or UserRole.Member)
                && InSeasonScope(user.Id, user.Role);
            var owner = audience.IncludeOwner && user.Role == UserRole.Owner;
            var stockManager = audience.IncludeStockManagers
                && (user.Role == UserRole.Owner || (user.Role == UserRole.Member && user.CanManageStock));
            var seasonMember = audience.IncludeSeasonMembers
                && (user.Role == UserRole.Owner || (user.Role == UserRole.Member && assignedToSeason.Contains(user.Id)));

            // Thuộc nhiều nhóm của cùng sự kiện vẫn chỉ nhận một thông báo.
            if (named || owner || stockManager || seasonMember)
            {
                recipients.Add(user.Id);
            }
        }

        return recipients;
    }
}
