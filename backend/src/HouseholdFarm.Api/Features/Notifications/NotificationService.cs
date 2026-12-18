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
    public async Task<IReadOnlyList<Guid>> NotifyAsync(NotificationEvent notification, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(notification.Message) || notification.Message.Length > NotificationConfiguration.MessageMaxLength)
        {
            throw new ArgumentException("Câu thông báo trống hoặc quá 500 ký tự.", nameof(notification));
        }

        if (notification.DedupKey is { Length: > NotificationConfiguration.DedupKeyMaxLength })
        {
            throw new ArgumentException("Khóa chống lặp quá 200 ký tự.", nameof(notification));
        }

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

        Guid? actorId = currentUser.IsAuthenticated ? currentUser.UserId : null;
        foreach (var recipientId in recipients)
        {
            db.Notifications.Add(new Notification
            {
                RecipientId = recipientId,
                Type = notification.Type,
                TargetId = notification.TargetId,
                Message = notification.Message,
                ActorId = actorId,
                DedupKey = notification.DedupKey,
            });
        }

        return recipients;
    }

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
