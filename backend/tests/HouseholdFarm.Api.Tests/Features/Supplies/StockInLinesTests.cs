using System.Net;
using System.Net.Http.Json;
using HouseholdFarm.Api.Common.Auditing;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Tests.Features.Supplies;

/// <summary>Nhập kho nhiều dòng trong một lần ghi (FR-SUP-11, BR-SUP-13).</summary>
public class StockInLinesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string TransactionsPath = "/api/stock-transactions";

    [Fact(DisplayName = "BR-SUP-13: ba dòng hợp lệ tạo ba giao dịch In chung ngày nhập và ba nhật ký StockIn")]
    public async Task StockInLines_ThreeLines_CreatesThreeTransactions()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var a = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);
        var b = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT002", ct);
        var c = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT003", ct);
        var client = factory.CreateClientFor(household.MemberWithAllPermissions);

        var response = await client.PostAsJsonAsync(
            TransactionsPath,
            StockInLines(Line(c.Id, 1m, 50_000m), Line(a.Id, 10m, 20_000m, " Bao lớn "), Line(b.Id, 2.5m, 8_000m)),
            ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var items = (await response.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(3, items.Count);
        // Phản hồi giữ thứ tự dòng đã gửi, không theo thứ tự khóa.
        Assert.Equal([c.Id, a.Id, b.Id], items.Select(i => i.GetProperty("supplyId").GetGuid()));
        Assert.All(items, i =>
        {
            Assert.Equal("In", i.GetProperty("type").GetString());
            Assert.Equal("2026-10-01", i.GetProperty("transactionDate").GetString());
        });
        Assert.Equal(200_000m, items[1].GetProperty("totalCost").GetDecimal());
        Assert.Equal("Bao lớn", items[1].GetProperty("note").GetString());

        await using var db = factory.Postgres.CreateDbContext();
        var ids = items.Select(i => i.GetProperty("id").GetGuid()).ToList();
        var logs = await db.AuditLogs.IgnoreQueryFilters().Where(l => ids.Contains(l.EntityId!.Value)).ToListAsync(ct);
        Assert.Equal(3, logs.Count);
        Assert.All(logs, l => Assert.Equal(AuditActions.StockTransactionStockIn, l.Action));
        var supplyA = await db.Supplies.IgnoreQueryFilters().SingleAsync(s => s.Id == a.Id, ct);
        Assert.Equal(20_000m, supplyA.AverageUnitCost);
    }

    [Fact(DisplayName = "BR-SUP-13, BR-GEN-13: một dòng vật tư Inactive trả CATALOG_INACTIVE, không lưu dòng nào")]
    public async Task StockInLines_OneInactiveSupply_SavesNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var active = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);
        var inactive = await SupplyTestData.CreateSupplyAsync(
            factory.Postgres, household, "VT002", ct, status: RecordStatus.Inactive);

        var response = await factory.CreateClientFor(household.Owner).PostAsJsonAsync(
            TransactionsPath, StockInLines(Line(active.Id, 10m, 20_000m), Line(inactive.Id, 5m, 10_000m)), ct);

        var body = await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.CatalogInactive, ct);
        Assert.Equal("lines[1].supplyId", body.GetProperty("details").GetProperty("field").GetString());
        await using var db = factory.Postgres.CreateDbContext();
        Assert.False(await db.StockTransactions.IgnoreQueryFilters()
            .AnyAsync(t => t.SupplyId == active.Id || t.SupplyId == inactive.Id, ct));
        Assert.Equal(0m, (await db.Supplies.IgnoreQueryFilters().SingleAsync(s => s.Id == active.Id, ct)).AverageUnitCost);
    }

    [Fact(DisplayName = "BR-SUP-13: hai dòng cùng vật tư trả VALIDATION_ERROR ở lines[1].supplyId")]
    public async Task StockInLines_DuplicateSupply_ReturnsValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var supply = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);

        var response = await factory.CreateClientFor(household.Owner).PostAsJsonAsync(
            TransactionsPath, StockInLines(Line(supply.Id, 10m, 20_000m), Line(supply.Id, 5m, 21_000m)), ct);

        var body = await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
        Assert.True(body.GetProperty("errors").TryGetProperty("lines[1].supplyId", out _));
        await using var db = factory.Postgres.CreateDbContext();
        Assert.False(await db.StockTransactions.IgnoreQueryFilters().AnyAsync(t => t.SupplyId == supply.Id, ct));
    }

    [Fact(DisplayName = "BR-SUP-13: số lượng ≤ 0 ở một dòng trả VALIDATION_ERROR theo đúng dòng")]
    public async Task StockInLines_InvalidQuantity_ReportsLine()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var a = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);
        var b = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT002", ct);

        var response = await factory.CreateClientFor(household.Owner).PostAsJsonAsync(
            TransactionsPath, StockInLines(Line(a.Id, 10m, 20_000m), Line(b.Id, 0m, 21_000m)), ct);

        var body = await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
        Assert.True(body.GetProperty("errors").TryGetProperty("lines[1].quantity", out _));
    }

    [Fact(DisplayName = "BR-SUP-13, BR-GEN-10: gửi lại cùng các requestId không tạo thêm giao dịch")]
    public async Task StockInLines_SameRequestIdsTwice_CreatesOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var a = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);
        var b = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT002", ct);
        var client = factory.CreateClientFor(household.Owner);
        var body = StockInLines(Line(a.Id, 10m, 20_000m), Line(b.Id, 5m, 10_000m));

        var first = await client.PostAsJsonAsync(TransactionsPath, body, ct);
        var second = await client.PostAsJsonAsync(TransactionsPath, body, ct);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var firstIds = (await first.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray().Select(i => i.GetProperty("id").GetGuid());
        var secondIds = (await second.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray().Select(i => i.GetProperty("id").GetGuid());
        Assert.Equal(firstIds, secondIds);
        await using var db = factory.Postgres.CreateDbContext();
        Assert.Equal(2, await db.StockTransactions.IgnoreQueryFilters().CountAsync(t => t.SupplyId == a.Id || t.SupplyId == b.Id, ct));
        Assert.Equal(20_000m, (await db.Supplies.IgnoreQueryFilters().SingleAsync(s => s.Id == a.Id, ct)).AverageUnitCost);
    }

    [Fact(DisplayName = "BR-SUP-13: nhiều dòng chỉ dùng cho nhập kho; Thành viên hộ thiếu quyền Kho bị FORBIDDEN")]
    public async Task StockInLines_WrongTypeOrNoPermission_IsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var supply = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);

        var wrongType = await factory.CreateClientFor(household.Owner).PostAsJsonAsync(
            TransactionsPath, StockInLines(Line(supply.Id, 10m, 20_000m)) with { type = "Adjustment" }, ct);
        var forbidden = await factory.CreateClientFor(household.Member).PostAsJsonAsync(
            TransactionsPath, StockInLines(Line(supply.Id, 10m, 20_000m)), ct);

        await wrongType.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
        await forbidden.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
    }

    private static StockInLinesBody StockInLines(params LineBody[] lines) => new("In", "2026-10-01", lines);

    private static LineBody Line(Guid supplyId, decimal quantity, decimal unitCost, string? note = null) =>
        new(Guid.CreateVersion7(), supplyId, quantity, unitCost, note);

    private sealed record StockInLinesBody(string type, string transactionDate, LineBody[] lines);

    private sealed record LineBody(Guid requestId, Guid supplyId, decimal quantity, decimal unitCost, string? note);
}
