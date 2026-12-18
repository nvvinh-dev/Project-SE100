using System.Net;
using System.Net.Http.Json;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Tests.Features.Notifications;

public class NotificationInboxTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Path = "/api/notifications";

    [Fact(DisplayName = "TC-35: sau thu hồi phân công, thành viên vẫn đọc được thông báo nhưng không mở được mùa vụ")]
    public async Task TC35_UnassignedMember_CanReadNotificationButCannotOpenSeason()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        var owner = factory.CreateClientFor(household.Owner);
        var member = factory.CreateClientFor(household.Member);
        var assigned = await owner.PostAsJsonAsync("/api/season-assignments", new { seasonId = season.Id, userId = household.Member.Id }, ct);
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        var assignmentId = (await assigned.ReadJsonAsync(ct)).GetProperty("data").GetProperty("id").GetGuid();
        var seasonPath = $"/api/seasons/{season.Id}";
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync(seasonPath, ct)).StatusCode);
        var inbox = $"{Path}?type=SeasonAssigned";
        var before = await member.GetAsync(inbox, ct);
        var notice = Assert.Single((await before.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray());
        var id = notice.GetProperty("id").GetGuid();
        Assert.Equal(season.Id, notice.GetProperty("targetId").GetGuid());
        Assert.Null(notice.GetProperty("readAt").GetString());

        var revoked = await owner.PostAsJsonAsync($"/api/season-assignments/{assignmentId}/unassign", new { confirmed = true }, ct);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        var read = await member.PostAsync($"{Path}/{id}/mark-as-read", null, ct);
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
        await (await member.GetAsync(seasonPath, ct)).AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        var after = await member.GetAsync(inbox, ct);
        var retained = Assert.Single((await after.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray());
        Assert.Equal(id, retained.GetProperty("id").GetGuid());
        Assert.NotNull(retained.GetProperty("readAt").GetString());
    }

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

    [Fact(DisplayName = "FR-NTF-02: lọc loại và trạng thái trước khi phân trang tin của chính mình")]
    public async Task List_FiltersBeforePaging_ReturnsOwnNotifications()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var items = Enumerable.Range(0, 3).Select(i => Create(household.Owner.Id, i)).ToList();
        var read = Create(household.Owner.Id, 4);
        read.ReadAt = new DateTime(2026, 12, 17, 4, 0, 0, DateTimeKind.Utc);
        var otherType = Create(household.Owner.Id, 5);
        otherType.Type = NotificationType.LowStock;
        otherType.TargetId = Guid.CreateVersion7();
        db.Notifications.AddRange(items);
        db.Notifications.AddRange(read, otherType, Create(household.Member.Id, 6));
        await db.SaveChangesAsync(ct);

        var client = factory.CreateClientFor(household.Owner);
        var response = await client.GetAsync($"{Path}?type=PermissionsChanged&isRead=false&page=2&pageSize=2", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.ReadJsonAsync(ct);
        var meta = body.GetProperty("meta");
        Assert.Equal(3, meta.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, meta.GetProperty("page").GetInt32());
        var oldest = items.OrderBy(n => n.CreatedAt).ThenBy(n => n.Id).First();
        Assert.Equal(oldest.Id, Assert.Single(body.GetProperty("data").EnumerateArray()).GetProperty("id").GetGuid());

        var readPage = await (await client.GetAsync($"{Path}?isRead=true", ct)).ReadJsonAsync(ct);
        Assert.Equal(read.Id, Assert.Single(readPage.GetProperty("data").EnumerateArray()).GetProperty("id").GetGuid());
        await (await client.GetAsync($"{Path}?page=0", ct))
            .AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
    }

    [Fact(DisplayName = "TC-36: chỉ xóa thật thông báo của mình, tin người khác trong hộ trả NOT_FOUND")]
    public async Task TC36_Delete_SameHousehold_OnlyOwnNotificationRemoved()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var own = Create(household.Member.Id, 1);
        var other = Create(household.Owner.Id, 2);
        db.Notifications.AddRange(own, other);
        await db.SaveChangesAsync(ct);
        var client = factory.CreateClientFor(household.Member);
        await (await client.DeleteAsync($"{Path}/{other.Id}", ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{Path}/{own.Id}", ct)).StatusCode);
        await (await client.DeleteAsync($"{Path}/{own.Id}", ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        Assert.False(await db.Notifications.AnyAsync(n => n.Id == own.Id, ct));
        Assert.True(await db.Notifications.AnyAsync(n => n.Id == other.Id, ct));
    }

    private static Notification Create(Guid recipientId, int index) => new()
    {
        RecipientId = recipientId,
        Type = NotificationType.PermissionsChanged,
        Message = $"Thay đổi quyền lần {index}",
    };
}
