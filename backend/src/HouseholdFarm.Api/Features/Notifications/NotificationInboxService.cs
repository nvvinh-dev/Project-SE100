using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Responses;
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

    private static IQueryable<NotificationListItem> NewestFirst(IQueryable<Notification> items) =>
        items.AsNoTracking().OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Select(n => new NotificationListItem(n.Id, n.Type, n.TargetId, n.Message, n.CreatedAt, n.ReadAt));

    public Task<PagedResult<NotificationListItem>> GetListAsync(NotificationQuery query, CancellationToken ct)
    {
        var items = Mine();
        if (query.Type is { } type)
        {
            items = items.Where(n => n.Type == type);
        }

        if (query.IsRead is { } isRead)
        {
            items = items.Where(n => (n.ReadAt != null) == isRead);
        }

        return NewestFirst(items).ToPagedResultAsync(query, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        // BR-NTF-01: kiểm tra người nhận ngay trong câu xóa, không để lộ tin của người khác.
        if (await Mine().Where(n => n.Id == id).ExecuteDeleteAsync(ct) == 0)
        {
            throw AppException.NotFound("thông báo");
        }
    }

    public async Task<NotificationSummaryResponse> GetSummaryAsync(CancellationToken ct)
    {
        var mine = Mine();
        await timeNotifications.CreateMissingAsync(ct);
        var unreadCount = await mine.CountAsync(n => n.ReadAt == null, ct);
        var recent = await NewestFirst(mine).Take(10).ToListAsync(ct);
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
