using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Ai;
using HouseholdFarm.Api.Tests.Features.Supplies;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using static HouseholdFarm.Api.Tests.Features.Ai.AiTestHelpers;

namespace HouseholdFarm.Api.Tests.Features.Ai;

/// <summary>Gợi ý lịch công việc ban đầu cho mùa vụ (FR-AI-04, BR-AI-03).</summary>
public class AITaskPlanDraftTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string DraftsPath = "/api/ai/task-plan-drafts";

    private const string ReferenceInfo = "Bón thúc sau 20 ngày";

    [Fact(DisplayName = "FR-AI-04: gợi ý lịch có ngày trong khoảng mùa vụ, khớp vật tư của hộ, không tạo công việc nào, tính một lượt")]
    public async Task Create_ReturnsDraft_SavesNothing_RecordsUsage()
    {
        var ct = TestContext.Current.CancellationToken;
        var ai = new FakeAIClient();
        await using var app = factory.WithFakeAI(ai);
        var start = app.Today().AddDays(10);
        var (household, season) = await ArrangeSeasonAsync(start, ct, ReferenceInfo);
        var npk = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct, name: "Phân NPK");
        ai.ThenText(
            $$"""
            ```json
            [{"type":"Fertilizing","scheduledDate":"{{start.AddDays(20):yyyy-MM-dd}}","note":"Bón thúc",
              "supplies":[{"supplyCode":"vt001","quantity":5},{"supplyCode":"VT001","quantity":9},{"supplyCode":"VT999","quantity":1}]},
             {"type":"Tỉa cành","scheduledDate":"{{start:yyyy-MM-dd}}"},
             {"type":"Watering","scheduledDate":"{{start.AddDays(-1):yyyy-MM-dd}}"},
             {"type":"Watering","scheduledDate":"{{start.AddDays(101):yyyy-MM-dd}}"},
             {"type":"Watering","scheduledDate":"ngày mai"},
             {"type":"Weeding","scheduledDate":"2026-
            """);

        var response = await PostAsync(app, household.Owner, season, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        Assert.True(data.GetProperty("hasSourceData").GetBoolean());
        var tasks = data.GetProperty("tasks");
        // Ngày ngoài khoảng mùa vụ, ngày không đọc được, dòng bị cắt giữa chừng đều bị bỏ; còn lại xếp theo ngày.
        Assert.Equal(2, tasks.GetArrayLength());
        Assert.Equal("Other", tasks[0].GetProperty("type").GetString());
        Assert.Equal("Tỉa cành", tasks[0].GetProperty("typeOther").GetString());
        Assert.Equal(start.ToString("yyyy-MM-dd"), tasks[0].GetProperty("scheduledDate").GetString());
        Assert.Equal("Fertilizing", tasks[1].GetProperty("type").GetString());
        Assert.Equal("Bón thúc", tasks[1].GetProperty("note").GetString());
        var supplies = tasks[1].GetProperty("supplies");
        Assert.Equal(1, supplies.GetArrayLength());
        Assert.Equal(npk.Id.ToString(), supplies[0].GetProperty("supplyId").GetString());
        Assert.Equal(5m, supplies[0].GetProperty("plannedQuantity").GetDecimal());
        Assert.Equal(1, data.GetProperty("quota").GetProperty("used").GetInt32());

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        Assert.False(await db.FarmTasks.AnyAsync(ct));
        Assert.Equal(AIFeature.TaskPlanDraft, Assert.Single(await UsagesAsync(factory.Postgres, household, ct)).Feature);
    }

    [Fact(DisplayName = "FR-AI-04: gửi cho AI thông tin tham khảo của cây và công việc mùa trước cùng cây, không gửi dữ liệu cá nhân")]
    public async Task Create_SendsReferenceInfoAndPreviousTasks_WithoutPersonalData()
    {
        var ct = TestContext.Current.CancellationToken;
        var ai = new FakeAIClient().ThenText("[]");
        await using var app = factory.WithFakeAI(ai);
        var start = app.Today().AddDays(10);
        var (household, season) = await ArrangeSeasonAsync(start, ct, ReferenceInfo);
        await SeedPreviousSeasonAsync(household, season, start.AddDays(-200), FarmTaskType.Spraying, 33, SeasonStatus.Closed, ct);
        await SeedPreviousSeasonAsync(household, season, start.AddDays(-400), FarmTaskType.Weeding, 44, SeasonStatus.Cancelled, ct);

        var response = await PostAsync(app, household.Owner, season, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tasks = (await response.ReadJsonAsync(ct)).GetProperty("data").GetProperty("tasks");
        Assert.Equal(0, tasks.GetArrayLength());
        var sent = Assert.IsType<AIUserTurn>(Assert.Single(Assert.Single(ai.Requests).Turns)).Text;
        using var json = JsonDocument.Parse(sent);
        Assert.Equal(ReferenceInfo, json.RootElement.GetProperty("muaVu").GetProperty("thongTinThamKhao").GetString());
        var previous = json.RootElement.GetProperty("muaTruoc");
        Assert.Equal(1, previous.GetArrayLength());
        var task = previous[0].GetProperty("congViec")[0];
        Assert.Equal("Spraying", task.GetProperty("loai").GetString());
        Assert.Equal(33, task.GetProperty("soNgaySauKhiBatDau").GetInt32());

        // BR-AI-07
        Assert.DoesNotContain(household.Owner.PhoneNumber!, sent);
        Assert.DoesNotContain(household.Owner.FullName, sent);
        Assert.DoesNotContain("Gọi 0911222333", sent);
    }

    [Fact(DisplayName = "FR-AI-04: cây chưa có thông tin tham khảo, hộ chưa có mùa trước thì không gọi AI, không tính lượt")]
    public async Task Create_WithoutSourceData_DoesNotCallAI()
    {
        var ct = TestContext.Current.CancellationToken;
        var ai = new FakeAIClient();
        await using var app = factory.WithFakeAI(ai);
        var (household, season) = await ArrangeSeasonAsync(app.Today().AddDays(10), ct);

        var response = await PostAsync(app, household.Owner, season, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False((await response.ReadJsonAsync(ct)).GetProperty("data").GetProperty("hasSourceData").GetBoolean());
        Assert.Empty(ai.Requests);
        Assert.Empty(await UsagesAsync(factory.Postgres, household, ct));
    }

    [Fact(DisplayName = "FR-AI-04: mùa vụ đang canh tác thì không gợi ý ngày đã qua")]
    public async Task Create_InProgressSeason_DropsPastDates()
    {
        var ct = TestContext.Current.CancellationToken;
        var ai = new FakeAIClient();
        await using var app = factory.WithFakeAI(ai);
        var today = app.Today();
        var (household, season) = await ArrangeSeasonAsync(today.AddDays(-30), ct, ReferenceInfo, SeasonStatus.InProgress);
        ai.ThenText(
            $$"""
            [{"type":"Watering","scheduledDate":"{{today.AddDays(-1):yyyy-MM-dd}}"},{"type":"Watering","scheduledDate":"{{today:yyyy-MM-dd}}"}]
            """);

        var response = await PostAsync(app, household.Owner, season, ct);

        var tasks = (await response.ReadJsonAsync(ct)).GetProperty("data").GetProperty("tasks");
        Assert.Equal(1, tasks.GetArrayLength());
        Assert.Equal(today.ToString("yyyy-MM-dd"), tasks[0].GetProperty("scheduledDate").GetString());
    }

    [Fact(DisplayName = "FR-AI-04: chỉ Chủ hộ được gợi ý lịch; Thành viên hộ, Nhân công bị FORBIDDEN, hộ khác NOT_FOUND")]
    public async Task Create_NotOwner_IsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var ai = new FakeAIClient();
        await using var app = factory.WithFakeAI(ai);
        var (household, season) = await ArrangeSeasonAsync(app.Today().AddDays(10), ct, ReferenceInfo);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.MemberWithAllPermissions, ct);
        var otherHousehold = await factory.CreateHouseholdAsync(ct);

        var member = await PostAsync(app, household.MemberWithAllPermissions, season, ct);
        var worker = await PostAsync(app, household.Worker, season, ct);
        var other = await PostAsync(app, otherHousehold.Owner, season, ct);

        await member.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
        await worker.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
        await other.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        Assert.Empty(ai.Requests);
    }

    [Fact(DisplayName = "BR-SEA-10: mùa vụ đã chốt không gợi ý lịch được")]
    public async Task Create_ClosedSeason_ReturnsSeasonInvalidState()
    {
        var ct = TestContext.Current.CancellationToken;
        var ai = new FakeAIClient();
        await using var app = factory.WithFakeAI(ai);
        var (household, season) = await ArrangeSeasonAsync(app.Today().AddDays(-30), ct, ReferenceInfo, SeasonStatus.Closed);

        var response = await PostAsync(app, household.Owner, season, ct);

        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SeasonInvalidState, ct);
        Assert.Empty(ai.Requests);
    }

    [Fact(DisplayName = "BR-AI-08: AI trả nội dung không đọc được thì AI_UNAVAILABLE, không tính lượt")]
    public async Task Create_WhenReplyIsNotJson_ReturnsAIUnavailable()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = factory.WithFakeAI(new FakeAIClient().ThenText("Xin lỗi, tôi không hiểu."));
        var (household, season) = await ArrangeSeasonAsync(app.Today().AddDays(10), ct, ReferenceInfo);

        var response = await PostAsync(app, household.Owner, season, ct);

        await response.AssertProblemAsync(HttpStatusCode.ServiceUnavailable, ErrorCodes.AIUnavailable, ct);
        Assert.Empty(await UsagesAsync(factory.Postgres, household, ct));
    }

    private static Task<HttpResponseMessage> PostAsync(
        WebApplicationFactory<Program> app, ApplicationUser user, Season season, CancellationToken ct) =>
        app.ClientFor(user).PostAsJsonAsync(DraftsPath, new { seasonId = season.Id }, ct);

    /// <summary>Mùa vụ dài 100 ngày từ <paramref name="start"/>.</summary>
    private async Task<(TestHousehold Household, Season Season)> ArrangeSeasonAsync(
        DateOnly start,
        CancellationToken ct,
        string? referenceInfo = null,
        SeasonStatus status = SeasonStatus.Planned)
    {
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, status, ct);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        await db.Seasons.Where(s => s.Id == season.Id).ExecuteUpdateAsync(
            s => s.SetProperty(x => x.StartDate, start).SetProperty(x => x.ExpectedHarvestDate, start.AddDays(100)), ct);
        await db.Crops.Where(c => c.Id == season.CropId).ExecuteUpdateAsync(
            s => s.SetProperty(c => c.ReferenceInfo, referenceInfo), ct);
        return (household, season);
    }

    private async Task SeedPreviousSeasonAsync(
        TestHousehold household,
        Season season,
        DateOnly start,
        FarmTaskType type,
        int dayOffset,
        SeasonStatus status,
        CancellationToken ct)
    {
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var previous = new Season
        {
            PlotId = season.PlotId,
            CropId = season.CropId,
            StartDate = start,
            ExpectedHarvestDate = start.AddDays(100),
            TargetYield = 1000m,
            Status = status,
        };
        db.Seasons.Add(previous);
        db.FarmTasks.Add(new FarmTask
        {
            SeasonId = previous.Id,
            AssigneeId = household.Owner.Id,
            Type = type,
            ScheduledDate = start.AddDays(dayOffset),
            Note = "Gọi 0911222333",
            Status = FarmTaskStatus.Pending,
        });
        await db.SaveChangesAsync(ct);
    }
}
