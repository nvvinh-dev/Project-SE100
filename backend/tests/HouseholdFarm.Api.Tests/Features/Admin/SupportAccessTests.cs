using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HouseholdFarm.Api.Common.Auditing;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Tests.Features.FarmTasks;
using HouseholdFarm.Api.Tests.Features.Sales;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Tests.Features.Admin;

/// <summary>Quản trị truy cập hỗ trợ dữ liệu một hộ: chỉ đọc, bắt buộc lý do, ghi nhật ký vào hộ được xem (FR-ADM-04, BR-USR-16).</summary>
public class SupportAccessTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string PathOf(Guid householdId) => $"/api/admin/households/{householdId}/support-access";

    [Fact(DisplayName = "FR-ADM-04: Quản trị xem tóm tắt hộ gồm thông tin hộ, thành viên, thửa, cây trồng, mùa vụ, số công việc theo trạng thái")]
    public async Task SupportAccess_Admin_ReturnsSummaryOfThatHouseholdOnly()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var other = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct, areaM2: 1500m);
        var crop = await TestData.CreateCropAsync(factory.Postgres, household, "Lúa ST25", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct, crop: crop);
        await FarmTaskTestData.CreateTaskAsync(factory.Postgres, household, season, new DateOnly(2026, 10, 5), ct);
        await FarmTaskTestData.CreateTaskAsync(factory.Postgres, household, season, new DateOnly(2026, 10, 6), ct);
        await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 10, 7), ct, status: FarmTaskStatus.Done);
        var otherPlot = await TestData.CreatePlotAsync(factory.Postgres, other, "TD009", ct);
        await TestData.CreateSeasonAsync(factory.Postgres, other, otherPlot, SeasonStatus.Planned, ct, taskAssignee: other.Owner);
        var admin = await factory.CreateSystemAdminAsync(ct);

        var response = await factory.CreateClientFor(admin)
            .PostAsJsonAsync(PathOf(household.Household.Id), new { reason = "Chủ hộ báo không thấy mùa vụ" }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        var info = data.GetProperty("household");
        Assert.Equal(household.Household.Id, info.GetProperty("id").GetGuid());
        Assert.Equal(household.Household.Code, info.GetProperty("code").GetString());

        var members = data.GetProperty("members").EnumerateArray().ToList();
        Assert.Equal(4, members.Count);
        var owner = members.Single(m => m.GetProperty("id").GetGuid() == household.Owner.Id);
        Assert.Equal("Owner", owner.GetProperty("role").GetString());
        Assert.Equal(household.Owner.FullName, owner.GetProperty("fullName").GetString());
        Assert.False(owner.GetProperty("isLocked").GetBoolean());
        Assert.False(owner.TryGetProperty("phone", out _));

        var plotItem = Assert.Single(data.GetProperty("plots").EnumerateArray());
        Assert.Equal("TD001", plotItem.GetProperty("code").GetString());
        Assert.Equal(1500m, plotItem.GetProperty("areaM2").GetDecimal());
        var cropItem = Assert.Single(data.GetProperty("crops").EnumerateArray());
        Assert.Equal("Lúa ST25", cropItem.GetProperty("name").GetString());
        var seasonItem = Assert.Single(data.GetProperty("seasons").EnumerateArray());
        Assert.Equal(season.Id, seasonItem.GetProperty("id").GetGuid());
        Assert.Equal("InProgress", seasonItem.GetProperty("status").GetString());
        Assert.Equal("TD001", seasonItem.GetProperty("plotCode").GetString());
        Assert.Equal("Lúa ST25", seasonItem.GetProperty("cropName").GetString());

        var counts = data.GetProperty("farmTaskCounts").EnumerateArray()
            .ToDictionary(c => c.GetProperty("status").GetString()!, c => c.GetProperty("count").GetInt32());
        Assert.Equal(
            new Dictionary<string, int> { ["Pending"] = 2, ["WaitingForSupply"] = 0, ["Done"] = 1, ["Cancelled"] = 0 },
            counts);
    }

    [Fact(DisplayName = "BR-USR-16: mỗi lần xem ghi một dòng Household.SupportAccess vào hộ được xem kèm lý do; Chủ hộ thấy dòng này")]
    public async Task SupportAccess_LogsToViewedHousehold_OwnerSeesLog()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var admin = await factory.CreateSystemAdminAsync(ct);

        var response = await factory.CreateClientFor(admin)
            .PostAsJsonAsync(PathOf(household.Household.Id), new { reason = "  Hỗ trợ kiểm tra thửa  " }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var log = await AuditLogAssertions.AssertSingleAsync(
            factory.Postgres,
            household.Household.Id,
            AuditActions.HouseholdSupportAccess,
            household.Household.Id,
            ct,
            reason: "Hỗ trợ kiểm tra thửa");
        Assert.Equal(admin.Id, log.ActorId);

        var logs = await factory.CreateClientFor(household.Owner)
            .GetAsync($"/api/audit-logs?action={AuditActions.HouseholdSupportAccess}", ct);
        Assert.Equal(HttpStatusCode.OK, logs.StatusCode);
        var item = Assert.Single((await logs.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray());
        Assert.Equal("Hỗ trợ kiểm tra thửa", item.GetProperty("reason").GetString());
        Assert.Equal(admin.Id, item.GetProperty("actorId").GetGuid());

        // Mỗi lần xem là một lần truy cập mới, ghi thêm một dòng.
        await factory.CreateClientFor(admin).PostAsJsonAsync(PathOf(household.Household.Id), new { reason = "Lần hai" }, ct);
        await using var db = factory.Postgres.CreateDbContext();
        Assert.Equal(2, await db.AuditLogs.IgnoreQueryFilters().CountAsync(
            l => l.HouseholdId == household.Household.Id && l.Action == AuditActions.HouseholdSupportAccess, ct));
    }

    [Fact(DisplayName = "BR-GEN-06: thiếu lý do hoặc lý do chỉ có khoảng trắng trả VALIDATION_ERROR, không ghi nhật ký")]
    public async Task SupportAccess_WithoutReason_ReturnsValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var admin = await factory.CreateSystemAdminAsync(ct);
        var client = factory.CreateClientFor(admin);

        foreach (var body in new object[] { new { reason = "" }, new { reason = "   " }, new { } })
        {
            await (await client.PostAsJsonAsync(PathOf(household.Household.Id), body, ct))
                .AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
        }

        await AuditLogAssertions.AssertNoneAsync(factory.Postgres, household.Household.Id, ct);
    }

    [Fact(DisplayName = "BR-GEN-06: giới hạn 500 ký tự của lý do tính sau khi bỏ khoảng trắng hai đầu")]
    public async Task SupportAccess_ReasonLength_CountsTrimmedText()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var admin = await factory.CreateSystemAdminAsync(ct);
        var client = factory.CreateClientFor(admin);

        var padded = $"{new string(' ', 20)}{new string('a', 500)}{new string(' ', 20)}";
        Assert.Equal(
            HttpStatusCode.OK,
            (await client.PostAsJsonAsync(PathOf(household.Household.Id), new { reason = padded }, ct)).StatusCode);

        await (await client.PostAsJsonAsync(PathOf(household.Household.Id), new { reason = new string('a', 501) }, ct))
            .AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
    }

    [Fact(DisplayName = "BR-USR-16: bản tóm tắt không có giá, chi phí, doanh thu, công nợ, giá trị kho")]
    public async Task SupportAccess_ResponseHasNoMoneyFields()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        var customer = await SaleTestData.CreateCustomerAsync(factory.Postgres, household, ct);
        await SaleTestData.CreateHarvestAsync(factory.Postgres, household, season.Id, 100m, ct);
        await SaleTestData.CreateSaleAsync(factory.Postgres, household, season.Id, ct, quantity: 50m, customerId: customer.Id);
        var admin = await factory.CreateSystemAdminAsync(ct);

        var response = await factory.CreateClientFor(admin)
            .PostAsJsonAsync(PathOf(household.Household.Id), new { reason = "Kiểm tra" }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var names = PropertyNames((await response.ReadJsonAsync(ct)).GetProperty("data")).ToList();
        string[] moneyWords = ["price", "cost", "revenue", "amount", "outstanding", "paid", "value", "profit", "sale", "expense"];
        Assert.DoesNotContain(names, n => moneyWords.Any(w => n.Contains(w, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact(DisplayName = "FR-ADM-04: hộ không tồn tại trả NOT_FOUND")]
    public async Task SupportAccess_UnknownHousehold_ReturnsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        var admin = await factory.CreateSystemAdminAsync(ct);

        await (await factory.CreateClientFor(admin).PostAsJsonAsync(PathOf(Guid.CreateVersion7()), new { reason = "Kiểm tra" }, ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
    }

    [Fact(DisplayName = "Ma trận 2.5: Chủ hộ, Thành viên hộ, Nhân công gọi truy cập hỗ trợ trả FORBIDDEN, không ghi nhật ký")]
    public async Task SupportAccess_NotAdmin_ReturnsForbidden()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);

        foreach (var user in new[] { household.Owner, household.MemberWithAllPermissions, household.Worker })
        {
            await (await factory.CreateClientFor(user)
                    .PostAsJsonAsync(PathOf(household.Household.Id), new { reason = "Kiểm tra" }, ct))
                .AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
        }

        await AuditLogAssertions.AssertNoneAsync(factory.Postgres, household.Household.Id, ct);
    }

    private static IEnumerable<string> PropertyNames(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().SelectMany(p => PropertyNames(p.Value).Prepend(p.Name)),
            JsonValueKind.Array => element.EnumerateArray().SelectMany(PropertyNames),
            _ => [],
        };
}
