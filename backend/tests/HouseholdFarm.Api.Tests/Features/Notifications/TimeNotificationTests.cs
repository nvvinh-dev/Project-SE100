using System.Net;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Tests.Features.FarmTasks;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HouseholdFarm.Api.Tests.Features.Notifications;

public sealed class TimeNotificationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Path = "/api/notifications/unread-count";
    // 00:30 ngày 08/01 tại Việt Nam, cách mốc thu hoạch của mùa vụ mẫu đúng 7 ngày.
    private static readonly DateTimeOffset Now = new(2027, 1, 7, 17, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 1, 8);

    [Fact(DisplayName = "TC-34: mở đồng thời không lặp, đổi ngày giao việc tạo tin sắp đến hạn mới")]
    public async Task TC34_ParallelRequestsAndReschedule_OncePerRecipientAndDate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new FarmTaskTestData.FixedClockFactory(postgres, Now);
        var (household, season) = await ArrangeAsync(factory, ct);
        var task = await FarmTaskTestData.CreateTaskAsync(postgres, household, season, Today.AddDays(1), ct,
            assignee: household.Worker);
        var worker = factory.CreateClientFor(household.Worker);
        var counts = await Task.WhenAll(CountAsync(worker, ct), CountAsync(worker, ct));
        Assert.All(counts, count => Assert.Equal(1, count));
        await using var db = postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var notices = db.Notifications.AsNoTracking().Where(n => n.TargetId == task.Id);
        var first = await notices.SingleAsync(ct);
        Assert.Equal(household.Worker.Id, first.RecipientId);
        Assert.Equal(NotificationType.TaskDueSoon, first.Type);
        Assert.Null(first.ActorId);
        await CountAsync(factory.CreateClientFor(household.Owner), ct);
        Assert.Equal(1, await notices.CountAsync(n => n.RecipientId == household.Owner.Id, ct));
        var marked = await worker.PostAsync($"/api/notifications/{first.Id}/mark-as-read", null, ct);
        Assert.Equal(HttpStatusCode.NoContent, marked.StatusCode);
        Assert.Equal(0, await CountAsync(worker, ct));

        var stored = await db.FarmTasks.SingleAsync(t => t.Id == task.Id, ct);
        stored.ScheduledDate = Today.AddDays(2);
        await db.SaveChangesAsync(ct);
        Assert.Equal(1, await CountAsync(worker, ct));
        Assert.Equal(1, await CountAsync(worker, ct));
        var updated = await notices.SingleAsync(n => n.RecipientId == household.Worker.Id && n.Id != first.Id, ct);
        Assert.Equal(NotificationType.TaskDueSoon, updated.Type);
        Assert.NotEqual(first.DedupKey, updated.DedupKey);
        Assert.Contains("10/01/2027", updated.Message);
    }

    [Fact(DisplayName = "BR-TSK-12: mở muộn chỉ báo trễ hạn, không báo bù, bỏ việc hôm nay và đã kết thúc")]
    public async Task Poll_CurrentStateAndConfiguredWindow_OnlyRelevantTasks()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new FarmTaskTestData.FixedClockFactory(postgres, Now, upcomingDays: 1);
        var (household, season) = await ArrangeAsync(factory, ct);
        var late = await FarmTaskTestData.CreateTaskAsync(postgres, household, season, Today.AddDays(-10), ct,
            status: FarmTaskStatus.WaitingForSupply);
        var soon = await FarmTaskTestData.CreateTaskAsync(postgres, household, season, Today.AddDays(1), ct,
            assignee: household.Member);
        await FarmTaskTestData.CreateTaskAsync(postgres, household, season, Today, ct);
        await FarmTaskTestData.CreateTaskAsync(postgres, household, season, Today.AddDays(2), ct);
        await FarmTaskTestData.CreateTaskAsync(postgres, household, season, Today.AddDays(-2), ct, status: FarmTaskStatus.Done);
        await FarmTaskTestData.CreateTaskAsync(postgres, household, season, Today.AddDays(-3), ct, status: FarmTaskStatus.Cancelled);
        await CountAsync(factory.CreateClientFor(household.Owner), ct);
        await CountAsync(factory.CreateClientFor(household.Member), ct);
        await using var db = postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var notices = await db.Notifications.Where(n => n.Type != NotificationType.HarvestUpcoming).ToListAsync(ct);
        Assert.Equal(3, notices.Count);
        var overdue = Assert.Single(notices, n => n.Type == NotificationType.TaskOverdue);
        Assert.Equal(late.Id, overdue.TargetId);
        Assert.Equal(household.Owner.Id, overdue.RecipientId);
        Assert.Equal(2, notices.Count(n => n.TargetId == soon.Id && n.Type == NotificationType.TaskDueSoon));
    }

    [Fact(DisplayName = "BR-NTF-03: chỉ Chủ hộ và Thành viên được phân công nhận tin thu hoạch")]
    public async Task HarvestUpcoming_OnlyOwnerAndAssignedMember()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new FarmTaskTestData.FixedClockFactory(postgres, Now);
        var (household, season) = await ArrangeAsync(factory, ct);
        Assert.Equal(1, await CountAsync(factory.CreateClientFor(household.Owner), ct));
        Assert.Equal(1, await CountAsync(factory.CreateClientFor(household.Member), ct));
        Assert.Equal(0, await CountAsync(factory.CreateClientFor(household.MemberWithAllPermissions), ct));
        Assert.Equal(0, await CountAsync(factory.CreateClientFor(household.Worker), ct));
        Assert.Equal(0, await CountAsync(factory.CreateClientFor(await factory.CreateSystemAdminAsync(ct)), ct));
        await using var db = postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var notices = await db.Notifications.ToListAsync(ct);
        Assert.Equal(2, notices.Count);
        Assert.All(notices, n =>
        {
            Assert.Equal(NotificationType.HarvestUpcoming, n.Type);
            Assert.Equal(season.Id, n.TargetId);
            Assert.Null(n.ActorId);
        });

        var stored = await db.Seasons.SingleAsync(s => s.Id == season.Id, ct);
        stored.ExpectedHarvestDate = Today.AddDays(6);
        await db.SaveChangesAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        Assert.Equal(2, await CountAsync(owner, ct));
        Assert.Equal(2, await CountAsync(owner, ct));
    }

    [Fact(DisplayName = "BR-NTF-04: ngưỡng thu hoạch cấu hình bằng 0 chỉ báo mùa đang canh tác đúng hôm nay")]
    public async Task HarvestUpcoming_ZeroDays_OnlyTodayInProgress()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new FarmTaskTestData.FixedClockFactory(postgres, Now);
        factory.Services.GetRequiredService<IConfiguration>()["Notifications:HarvestUpcomingDays"] = "0";
        var (household, season) = await ArrangeAsync(factory, ct);
        var owner = factory.CreateClientFor(household.Owner);
        Assert.Equal(0, await CountAsync(owner, ct));
        await using var db = postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var stored = await db.Seasons.SingleAsync(s => s.Id == season.Id, ct);
        stored.ExpectedHarvestDate = Today.AddDays(-1);
        await db.SaveChangesAsync(ct);
        Assert.Equal(0, await CountAsync(owner, ct));
        stored.ExpectedHarvestDate = Today;
        stored.Status = SeasonStatus.Planned;
        await db.SaveChangesAsync(ct);
        Assert.Equal(0, await CountAsync(owner, ct));
        stored.Status = SeasonStatus.InProgress;
        await db.SaveChangesAsync(ct);
        Assert.Equal(1, await CountAsync(owner, ct));
        Assert.Equal(1, await CountAsync(owner, ct));
    }

    private async Task<(TestHousehold, Season)> ArrangeAsync(ApiFactory factory, CancellationToken ct)
    {
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(postgres, household, season, household.Member, ct);
        await TestData.AssignMemberAsync(postgres, household, season, household.Worker, ct);
        return (household, season);
    }

    private static async Task<int> CountAsync(HttpClient client, CancellationToken ct)
    {
        var response = await client.GetAsync(Path, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.ReadJsonAsync(ct)).GetProperty("data").GetProperty("unreadCount").GetInt32();
    }
}
