using System.Net;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Tests.Features.Notifications;

public class NotificationInboxTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Path = "/api/notifications";

    [Fact(DisplayName = "BR-NTF-06: đếm toàn bộ chưa đọc, lấy 10 tin mới nhất kể cả đã đọc")]
    public async Task Summary_MoreThanTen_ReturnsLatestForCurrentUser()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var items = Enumerable.Range(0, 13).Select(i => Create(household.Owner.Id, i)).ToList();
        db.Notifications.AddRange(items);
        db.Notifications.Add(Create(household.Member.Id, 14));
        await db.SaveChangesAsync(ct);
        // Các tin tạo cùng lượt có thể trùng thời điểm, khi đó sắp theo id.
        var ordered = items.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).ToList();
        ordered[0].ReadAt = new DateTime(2026, 12, 17, 4, 0, 0, DateTimeKind.Utc);
        await db.SaveChangesAsync(ct);

        var response = await factory.CreateClientFor(household.Owner).GetAsync($"{Path}/unread-count", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal(12, data.GetProperty("unreadCount").GetInt32());
        var recent = data.GetProperty("recent");
        Assert.Equal(ordered.Take(10).Select(n => n.Id),
            recent.EnumerateArray().Select(n => n.GetProperty("id").GetGuid()));
        Assert.NotNull(recent[0].GetProperty("readAt").GetString());
    }

    [Fact(DisplayName = "TC-36: không đánh dấu được thông báo người khác dù cùng hộ")]
    public async Task TC36_MarkAsRead_SameHousehold_OnlyOwnNotifications()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var first = Create(household.Owner.Id, 1);
        var second = Create(household.Owner.Id, 2);
        var other = Create(household.Member.Id, 3);
        db.Notifications.AddRange(first, second, other);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var client = factory.CreateClientFor(household.Owner);

        await (await client.PostAsync($"{Path}/{other.Id}/mark-as-read", null, ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"{Path}/{first.Id}/mark-as-read", null, ct)).StatusCode);
        var notices = db.Notifications.AsNoTracking();
        var readAt = (await notices.SingleAsync(n => n.Id == first.Id, ct)).ReadAt;
        Assert.NotNull(readAt);
        Assert.Null((await notices.SingleAsync(n => n.Id == second.Id, ct)).ReadAt);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"{Path}/{first.Id}/mark-as-read", null, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"{Path}/mark-all-as-read", null, ct)).StatusCode);
        Assert.Equal(readAt, (await notices.SingleAsync(n => n.Id == first.Id, ct)).ReadAt);
        Assert.NotNull((await notices.SingleAsync(n => n.Id == second.Id, ct)).ReadAt);
        Assert.Null((await notices.SingleAsync(n => n.Id == other.Id, ct)).ReadAt);
    }

    private static Notification Create(Guid recipientId, int index) => new()
    {
        RecipientId = recipientId,
        Type = NotificationType.PermissionsChanged,
        Message = $"Thay đổi quyền lần {index}",
    };
}
