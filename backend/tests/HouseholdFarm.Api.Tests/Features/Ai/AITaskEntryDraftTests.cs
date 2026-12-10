using System.Net;
using System.Net.Http.Json;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Ai;
using HouseholdFarm.Api.Tests.Features.Supplies;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static HouseholdFarm.Api.Tests.Features.Ai.AiTestHelpers;

namespace HouseholdFarm.Api.Tests.Features.Ai;

/// <summary>Nhập kết quả công việc bằng câu tự nhiên (FR-AI-03, BR-AI-03).</summary>
public class AITaskEntryDraftTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string DraftsPath = "/api/ai/task-entry-drafts";

    [Fact(DisplayName = "FR-AI-03: câu mẫu ra bản nháp đúng cấu trúc, khớp vật tư của hộ, không tạo bản ghi nào, tính một lượt")]
    public async Task Create_SampleSentence_ReturnsDraft_SavesNothing_RecordsUsage()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, task) = await ArrangeTaskAsync(ct);
        var npk = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct, name: "Phân NPK 16-16-8");
        var today = default(DateOnly);
        var ai = new FakeAIClient().Then(_ => new AIReply(
            $$"""
            ```json
            {"performedDate":"{{today:yyyy-MM-dd}}","actualDurationMinutes":90,"abnormalNote":null,
             "fieldNote":"Trời nắng","supplies":[
               {"supplyCode":"VT001","readName":"NPK","quantity":5},
               {"supplyCode":null,"readName":"phân chuồng","quantity":-2}]}
            ```
            """,
            []));
        await using var app = factory.WithFakeAI(ai);
        today = app.Today();

        var response = await app.ClientFor(household.Owner).PostAsJsonAsync(
            DraftsPath,
            new { farmTaskId = task.Id, text = "hôm nay bón 5kg NPK cho thửa TD001, trời nắng, mất 1 tiếng rưỡi" },
            ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal(app.Today().ToString("yyyy-MM-dd"), data.GetProperty("performedDate").GetString());
        Assert.Equal(90, data.GetProperty("actualDurationMinutes").GetInt32());
        Assert.Equal("Trời nắng", data.GetProperty("fieldNote").GetString());
        var supplies = data.GetProperty("supplies");
        Assert.Equal(2, supplies.GetArrayLength());
        Assert.Equal(npk.Id.ToString(), supplies[0].GetProperty("supplyId").GetString());
        Assert.Equal("Kilogram", supplies[0].GetProperty("unit").GetString());
        Assert.Equal(5m, supplies[0].GetProperty("actualQuantity").GetDecimal());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, supplies[1].GetProperty("supplyId").ValueKind);
        Assert.Equal("phân chuồng", supplies[1].GetProperty("readName").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, supplies[1].GetProperty("actualQuantity").ValueKind);
        Assert.Equal(1, data.GetProperty("quota").GetProperty("used").GetInt32());

        // BR-AI-07: không gửi tên, số điện thoại người trong hộ.
        var sent = Assert.IsType<AIUserTurn>(Assert.Single(Assert.Single(ai.Requests).Turns)).Text;
        Assert.Contains("VT001", sent);
        Assert.DoesNotContain(household.Member.PhoneNumber!, sent);
        Assert.DoesNotContain(household.Member.FullName, sent);

        // BR-AI-03: AI không tự lưu dữ liệu.
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var saved = await db.FarmTasks.AsNoTracking().Include(t => t.SupplyUsages).SingleAsync(t => t.Id == task.Id, ct);
        Assert.Equal(FarmTaskStatus.Pending, saved.Status);
        Assert.Null(saved.PerformedDate);
        Assert.Empty(saved.SupplyUsages);
        Assert.False(await db.StockTransactions.AnyAsync(ct));
        var usage = Assert.Single(await UsagesAsync(factory.Postgres, household, ct));
        Assert.Equal(AIFeature.TaskEntryDraft, usage.Feature);
    }

    [Fact(DisplayName = "FR-AI-03: người không được ghi kết quả công việc (Thành viên không tạo, không được giao; Nhân công) bị FORBIDDEN")]
    public async Task Create_UserNotAllowedToRecordResult_ReturnsForbidden()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, task) = await ArrangeTaskAsync(ct, assignee: household => household.Member);
        var season = new Season { Id = task.SeasonId };
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.MemberWithAllPermissions, ct);
        var ai = new FakeAIClient();
        await using var app = factory.WithFakeAI(ai);
        var body = new { farmTaskId = task.Id, text = "hôm nay tưới nước" };

        var other = await app.ClientFor(household.MemberWithAllPermissions).PostAsJsonAsync(DraftsPath, body, ct);
        var worker = await app.ClientFor(household.Worker).PostAsJsonAsync(DraftsPath, body, ct);

        await other.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
        await worker.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
        Assert.Empty(ai.Requests);
        Assert.Empty(await UsagesAsync(factory.Postgres, household, ct));
    }

    [Fact(DisplayName = "FR-AI-03: Thành viên được giao công việc tạo được bản nháp")]
    public async Task Create_AssignedMember_Succeeds()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, task) = await ArrangeTaskAsync(ct, assignee: household => household.Member);
        await using var app = factory.WithFakeAI(new FakeAIClient().ThenText("""{"performedDate":null,"supplies":[]}"""));

        var response = await app.ClientFor(household.Member)
            .PostAsJsonAsync(DraftsPath, new { farmTaskId = task.Id, text = "tưới nước xong" }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory(DisplayName = "BR-SEA-10: mùa vụ không đang canh tác thì không tạo bản nháp, không gọi AI, không tính lượt")]
    [InlineData(SeasonStatus.Planned)]
    [InlineData(SeasonStatus.Closed)]
    [InlineData(SeasonStatus.Cancelled)]
    public async Task Create_SeasonNotInProgress_ReturnsSeasonInvalidState(SeasonStatus status)
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, task) = await ArrangeTaskAsync(ct);
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            await db.Seasons.Where(s => s.Id == task.SeasonId).ExecuteUpdateAsync(
                s => s.SetProperty(x => x.Status, status), ct);
        }

        var ai = new FakeAIClient();
        await using var app = factory.WithFakeAI(ai);

        var response = await app.ClientFor(household.Owner)
            .PostAsJsonAsync(DraftsPath, new { farmTaskId = task.Id, text = "hôm nay tưới nước" }, ct);

        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SeasonInvalidState, ct);
        Assert.Empty(ai.Requests);
        Assert.Empty(await UsagesAsync(factory.Postgres, household, ct));
    }

    [Fact(DisplayName = "BR-AI-08: AI trả nội dung không đọc được thì AI_UNAVAILABLE, không tính lượt")]
    public async Task Create_WhenReplyIsNotJson_ReturnsAIUnavailable()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, task) = await ArrangeTaskAsync(ct);
        await using var app = factory.WithFakeAI(new FakeAIClient().ThenText("Xin lỗi, tôi không hiểu."));

        var response = await app.ClientFor(household.Owner)
            .PostAsJsonAsync(DraftsPath, new { farmTaskId = task.Id, text = "abc" }, ct);

        await response.AssertProblemAsync(HttpStatusCode.ServiceUnavailable, ErrorCodes.AIUnavailable, ct);
        Assert.Empty(await UsagesAsync(factory.Postgres, household, ct));
    }

    private async Task<(TestHousehold Household, FarmTask Task)> ArrangeTaskAsync(
        CancellationToken ct,
        Func<TestHousehold, ApplicationUser>? assignee = null)
    {
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var user = assignee?.Invoke(household) ?? household.Owner;
        var season = await TestData.CreateSeasonAsync(
            factory.Postgres, household, plot, SeasonStatus.InProgress, ct, taskAssignee: user);
        if (user.Role == UserRole.Member)
        {
            await TestData.AssignMemberAsync(factory.Postgres, household, season, user, ct);
        }

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var task = await db.FarmTasks.AsNoTracking().SingleAsync(t => t.SeasonId == season.Id, ct);
        return (household, task);
    }
}
