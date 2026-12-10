using System.Net;
using System.Text.Json;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Tests.Features.Supplies;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Tests.Features.Reports;

/// <summary>Giá trị vật tư còn trong kho trên báo cáo chi phí - doanh thu (FR-RPT-FIN-07, BR-RPT-14).</summary>
public class FinanceStockValueTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string FinancePath = "/api/reports/finance";

    [Fact(DisplayName = "BR-RPT-14: Chủ hộ, TV+Kho thấy tổng giá trị tồn hiện tại của mọi vật tư, không theo bộ lọc thời gian")]
    public async Task Get_OwnerOrStockMember_SeesStockValue()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        // Phân: tồn 10 - 4 = 6 kg × 22.000 = 132.000. Giống: tồn 3 × 5.000,005 = 15.000,015 → 15.000,02.
        // Thuốc ngừng sử dụng vẫn còn tồn 1 × 50.000 nên vẫn tính. Giao dịch Void không tính.
        var fertilizer = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct, averageUnitCost: 22_000m);
        var seed = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT002", ct, averageUnitCost: 5_000.005m);
        var pesticide = await SupplyTestData.CreateSupplyAsync(
            factory.Postgres, household, "VT003", ct, averageUnitCost: 50_000m, status: RecordStatus.Inactive);
        await SupplyTestData.CreateTransactionAsync(factory.Postgres, household, fertilizer, StockTransactionType.In, 10m, ct, unitCost: 22_000m);
        await SupplyTestData.CreateTransactionAsync(factory.Postgres, household, fertilizer, StockTransactionType.Adjustment, -4m, ct, unitCost: 22_000m);
        await SupplyTestData.CreateTransactionAsync(factory.Postgres, household, fertilizer, StockTransactionType.In, 100m, ct, unitCost: 22_000m, voided: true);
        await SupplyTestData.CreateTransactionAsync(factory.Postgres, household, seed, StockTransactionType.In, 3m, ct, unitCost: 5_000.005m);
        await SupplyTestData.CreateTransactionAsync(factory.Postgres, household, pesticide, StockTransactionType.In, 1m, ct, unitCost: 50_000m);

        // Kỳ lọc không chứa ngày nhập (01/10/2026) vẫn cho cùng số: giá trị kho tính tại thời điểm xem.
        var owner = await GetReportAsync(household.Owner, "from=2026-11-01&to=2026-11-30", ct);
        var stockMember = await GetReportAsync(household.MemberWithAllPermissions, "", ct);

        Assert.Equal(197_000.02m, owner.GetProperty("stockValue").GetDecimal());
        Assert.Equal(197_000.02m, stockMember.GetProperty("stockValue").GetDecimal());
    }

    [Fact(DisplayName = "BR-RPT-14: Thành viên hộ có Tài chính nhưng thiếu Kho không nhận trường stockValue")]
    public async Task Get_FinanceMemberWithoutStock_HasNoStockValue()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var supply = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct, averageUnitCost: 22_000m);
        await SupplyTestData.CreateTransactionAsync(factory.Postgres, household, supply, StockTransactionType.In, 10m, ct, unitCost: 22_000m);
        await using (var db = factory.Postgres.CreateDbContext())
        {
            await db.Users.Where(u => u.Id == household.Member.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.CanManageFinance, true), ct);
        }

        var report = await GetReportAsync(household.Member, "", ct);

        Assert.False(report.TryGetProperty("stockValue", out _));
        Assert.True(report.TryGetProperty("totalCost", out _));
    }

    private async Task<JsonElement> GetReportAsync(ApplicationUser user, string queryString, CancellationToken ct)
    {
        var response = await factory.CreateClientFor(user).GetAsync($"{FinancePath}?{queryString}", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.ReadJsonAsync(ct)).GetProperty("data");
    }
}
