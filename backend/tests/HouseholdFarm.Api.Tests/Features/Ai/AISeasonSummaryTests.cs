using System.Net;
using System.Net.Http.Json;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Ai;
using HouseholdFarm.Api.Tests.Features.Sales;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static HouseholdFarm.Api.Tests.Features.Ai.AiTestHelpers;

namespace HouseholdFarm.Api.Tests.Features.Ai;

/// <summary>Tóm tắt và so sánh mùa vụ bằng AI (FR-AI-01, BR-AI-05).</summary>
public class AISeasonSummaryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string SummariesPath = "/api/ai/season-summaries";

    // Dùng giờ thật: token đăng nhập được kiểm tra hạn theo giờ hệ thống.
    private static DateTimeOffset _now => TimeProvider.System.GetUtcNow();

    [Fact(DisplayName = "FR-AI-01: tóm tắt mùa vụ đã chốt gửi số liệu mùa vụ và mùa trước cùng thửa, lưu content, model, tính một lượt")]
    public async Task Create_ClosedSeason_SendsFactsWithPrevious_SavesModel_RecordsUsage()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var previous = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Closed, ct);
        await SetSeasonAsync(household, previous.Id, SeasonStatus.Closed, _now.UtcDateTime.AddDays(-60), ct, new DateOnly(2026, 5, 1));
        var season = await TestData.CreateSeasonAsync(
            factory.Postgres, household, plot, SeasonStatus.Closed, ct, taskAssignee: household.Member);
        await SetSeasonAsync(household, season.Id, SeasonStatus.Closed, _now.UtcDateTime.AddDays(-1), ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Member, ct);
        await SaleTestData.CreateHarvestAsync(factory.Postgres, household, previous.Id, 3_000m, ct);
        await SaleTestData.CreateHarvestAsync(factory.Postgres, household, season.Id, 4_500m, ct);
        await SaleTestData.CreateHarvestAsync(factory.Postgres, household, season.Id, 999m, ct, voided: true);
        await SaleTestData.CreateSaleAsync(factory.Postgres, household, season.Id, ct, quantity: 1_000m, unitPrice: 7_000m);
        var ai = new FakeAIClient().ThenText("Sản lượng 4.500 kg, thấp hơn mục tiêu 10%.");
        await using var app = factory.WithFakeAI(ai);

        var response = await app.ClientFor(household.Owner)
            .PostAsJsonAsync(SummariesPath, new { seasonId = season.Id }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        var summary = data.GetProperty("summary");
        Assert.Equal("Sản lượng 4.500 kg, thấp hơn mục tiêu 10%.", summary.GetProperty("content").GetString());
        Assert.False(summary.GetProperty("createdBeforeLastClose").GetBoolean());
        Assert.Equal(1, data.GetProperty("quota").GetProperty("used").GetInt32());

        var request = Assert.Single(ai.Requests);
        Assert.Empty(request.Tools);
        var facts = Assert.IsType<AIUserTurn>(Assert.Single(request.Turns)).Text;
        Assert.Contains("4500", facts);
        Assert.Contains("3000", facts);
        Assert.Contains("7000000", facts);
        Assert.DoesNotContain("999", facts);

        // BR-AI-07: không gửi số điện thoại, họ tên, địa chỉ cho dịch vụ AI.
        foreach (var user in new[] { household.Owner, household.Member, household.MemberWithAllPermissions, household.Worker })
        {
            Assert.DoesNotContain(user.PhoneNumber!, facts);
            Assert.DoesNotContain(user.FullName, facts);
        }

        Assert.DoesNotContain(household.Household.ProductionAddress!, facts);

        var model = app.Services.GetRequiredService<IOptions<AIOptions>>().Value.Model;
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var saved = await db.AISeasonSummaries.AsNoTracking().SingleAsync(s => s.SeasonId == season.Id, ct);
        Assert.Equal(model, saved.Model);
        var usage = Assert.Single(await UsagesAsync(factory.Postgres, household, ct));
        Assert.Equal(AIFeature.SeasonSummary, usage.Feature);
    }

    [Fact(DisplayName = "BR-AI-05: mùa vụ chưa chốt thì SEASON_INVALID_STATE, không gọi AI, không tính lượt")]
    public async Task Create_SeasonNotClosed_ReturnsSeasonInvalidState()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await SaleTestData.ArrangeSeasonAsync(factory, SeasonStatus.InProgress, ct);
        var ai = new FakeAIClient().ThenText("Không được gọi tới.");
        await using var app = factory.WithFakeAI(ai);

        var response = await app.ClientFor(household.Owner)
            .PostAsJsonAsync(SummariesPath, new { seasonId = season.Id }, ct);

        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SeasonInvalidState, ct);
        Assert.Empty(ai.Requests);
        Assert.Empty(await UsagesAsync(factory.Postgres, household, ct));
    }

    [Fact(DisplayName = "FR-AI-01: Thành viên không có TC, Nhân công không tạo, không xem được tóm tắt (FORBIDDEN)")]
    public async Task CreateAndGet_MemberWithoutFinanceOrWorker_ReturnsForbidden()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await SaleTestData.ArrangeSeasonAsync(factory, SeasonStatus.Closed, ct);
        await SetSeasonAsync(household, season.Id, SeasonStatus.Closed, _now.UtcDateTime.AddDays(-1), ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Member, ct);
        await SeedSummaryAsync(household, season.Id, _now.UtcDateTime, ct);
        var ai = new FakeAIClient();
        await using var app = factory.WithFakeAI(ai);

        foreach (var user in new[] { household.Member, household.Worker })
        {
            var client = app.ClientFor(user);
            var create = await client.PostAsJsonAsync(SummariesPath, new { seasonId = season.Id }, ct);
            var get = await client.GetAsync($"{SummariesPath}?seasonId={season.Id}", ct);

            await create.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
            await get.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
        }

        Assert.Empty(ai.Requests);
    }

    [Fact(DisplayName = "BR-USR-13: Thành viên có TC tạo được tóm tắt cho mùa vụ ngoài phân công")]
    public async Task Create_MemberWithFinanceOutsideAssignment_Succeeds()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await SaleTestData.ArrangeSeasonAsync(factory, SeasonStatus.Closed, ct);
        await SetSeasonAsync(household, season.Id, SeasonStatus.Closed, _now.UtcDateTime.AddDays(-1), ct);
        await using var app = factory.WithFakeAI(new FakeAIClient().ThenText("Chưa có mùa trước để so sánh."));

        var response = await app.ClientFor(household.MemberWithAllPermissions)
            .PostAsJsonAsync(SummariesPath, new { seasonId = season.Id }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact(DisplayName = "BR-AI-05: xem trả bản mới nhất, có cờ tạo trước lần chốt gần nhất; mùa vụ đã mở lại thì không trả")]
    public async Task GetLatest_FlagsSummaryCreatedBeforeLastClose_HidesWhenReopened()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await SaleTestData.ArrangeSeasonAsync(factory, SeasonStatus.Closed, ct);
        await SetSeasonAsync(household, season.Id, SeasonStatus.Closed, _now.UtcDateTime.AddDays(-10), ct);
        await SeedSummaryAsync(household, season.Id, _now.UtcDateTime.AddDays(-9), ct, "Bản cũ");
        var latest = await SeedSummaryAsync(household, season.Id, _now.UtcDateTime.AddDays(-8), ct, "Bản mới");
        await using var app = factory.WithFakeAI(new FakeAIClient());
        var client = app.ClientFor(household.Owner);
        var path = $"{SummariesPath}?seasonId={season.Id}";

        var beforeReopen = (await (await client.GetAsync(path, ct)).ReadJsonAsync(ct)).GetProperty("data");

        // Mở lại rồi chốt lại sau khi đã tạo tóm tắt.
        await SetSeasonAsync(household, season.Id, SeasonStatus.Closed, _now.UtcDateTime.AddDays(-1), ct);
        var afterReclose = (await (await client.GetAsync(path, ct)).ReadJsonAsync(ct)).GetProperty("data");

        await SetSeasonAsync(household, season.Id, SeasonStatus.InProgress, null, ct);
        var whileReopened = (await (await client.GetAsync(path, ct)).ReadJsonAsync(ct)).GetProperty("data");

        Assert.Equal(latest.Id.ToString(), beforeReopen.GetProperty("id").GetString());
        Assert.Equal("Bản mới", beforeReopen.GetProperty("content").GetString());
        Assert.False(beforeReopen.GetProperty("createdBeforeLastClose").GetBoolean());
        Assert.True(afterReclose.GetProperty("createdBeforeLastClose").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, whileReopened.ValueKind);
    }

    [Fact(DisplayName = "BR-AI-08: dịch vụ AI lỗi thì AI_UNAVAILABLE, không lưu tóm tắt, không tính lượt")]
    public async Task Create_WhenAIUnavailable_SavesNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await SaleTestData.ArrangeSeasonAsync(factory, SeasonStatus.Closed, ct);
        await SetSeasonAsync(household, season.Id, SeasonStatus.Closed, _now.UtcDateTime.AddDays(-1), ct);
        await using var app = factory.WithFakeAI(new FakeAIClient().ThenUnavailable());

        var response = await app.ClientFor(household.Owner)
            .PostAsJsonAsync(SummariesPath, new { seasonId = season.Id }, ct);

        await response.AssertProblemAsync(HttpStatusCode.ServiceUnavailable, ErrorCodes.AIUnavailable, ct);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        Assert.False(await db.AISeasonSummaries.AnyAsync(s => s.SeasonId == season.Id, ct));
        Assert.Empty(await UsagesAsync(factory.Postgres, household, ct));
    }

    private async Task SetSeasonAsync(
        TestHousehold household,
        Guid seasonId,
        SeasonStatus status,
        DateTime? closedAt,
        CancellationToken ct,
        DateOnly? startDate = null)
    {
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var season = await db.Seasons.SingleAsync(s => s.Id == seasonId, ct);
        season.Status = status;
        season.ClosedAt = closedAt;
        if (startDate is { } start)
        {
            season.StartDate = start;
            season.ExpectedHarvestDate = start.AddMonths(3);
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<AISeasonSummary> SeedSummaryAsync(
        TestHousehold household,
        Guid seasonId,
        DateTime createdAt,
        CancellationToken ct,
        string content = "Tóm tắt")
    {
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var summary = new AISeasonSummary { SeasonId = seasonId, Content = content, Model = "model-test" };
        db.AISeasonSummaries.Add(summary);
        await db.SaveChangesAsync(ct);

        // created_at do interceptor điền theo giờ hệ thống; đặt lại để giả lập thời điểm tạo.
        await db.AISeasonSummaries.Where(s => s.Id == summary.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.CreatedAt, createdAt), ct);
        summary.CreatedAt = createdAt;
        return summary;
    }
}
