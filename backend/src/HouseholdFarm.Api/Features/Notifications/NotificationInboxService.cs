using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Time;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.Notifications;

public sealed class NotificationInboxService(
    AppDbContext db,
    ICurrentUser currentUser,
    TimeNotificationService timeNotifications,
    IAppClock clock) : INotificationInboxService
{
    // BR-NTF-01: bộ lọc theo hộ vẫn cho thấy thông báo của người khác trong cùng hộ.
    private IQueryable<Notification> Mine()
    {
        currentUser.EnsureAuthenticated();
        return db.Notifications.Where(n => n.RecipientId == currentUser.UserId);
    }

    public async Task<NotificationSummaryResponse> GetSummaryAsync(CancellationToken ct)
    {
        var mine = Mine();
        await timeNotifications.CreateMissingAsync(ct);
        var unreadCount = await mine.CountAsync(n => n.ReadAt == null, ct);
        var recent = await mine.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Take(10)
            .Select(n => new NotificationListItem(n.Id, n.Type, n.TargetId, n.Message, n.CreatedAt, n.ReadAt))
            .ToListAsync(ct);
        return new NotificationSummaryResponse(unreadCount, recent);
    }

    public async Task MarkAsReadAsync(Guid id, CancellationToken ct)
    {
        var item = Mine().Where(n => n.Id == id);
        var now = clock.UtcNow;
        var changed = await item.Where(n => n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
        if (changed == 0 && !await item.AnyAsync(ct))
        {
            throw AppException.NotFound("thông báo");
        }
    }

    public async Task MarkAllAsReadAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        await Mine().Where(n => n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
    }
}
