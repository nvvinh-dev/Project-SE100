using System.Net;
using System.Net.Http.Json;
using HouseholdFarm.Api.Common.Auditing;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static HouseholdFarm.Api.Tests.Features.Sales.SaleTestData;

namespace HouseholdFarm.Api.Tests.Features.Sales;

/// <summary>Tạo giao dịch bán kèm thanh toán đầu, khách trả ngay (FR-SAL-10, BR-SAL-08).</summary>
public class SaleInitialPaymentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact(DisplayName = "BR-SAL-08: khách trả ngay một phần tạo thanh toán ngày bán, nhật ký Sale.Create và Payment.Create")]
    public async Task Create_WithInitialPayment_CreatesPaymentOnSaleDate()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await ArrangeSeasonAsync(factory, SeasonStatus.InProgress, ct);
        await CreateHarvestAsync(factory.Postgres, household, season.Id, 500m, ct);

        // 100 × 12.000 = 1.200.000 ₫, khách trả 500.000 ₫.
        var response = await factory.CreateClientFor(household.Owner)
            .PostAsJsonAsync(SalesPath, WithInitialPayment(Create(season.Id), 500_000m, "Trả trước"), ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        var saleId = data.GetProperty("id").GetGuid();
        Assert.Equal(500_000m, data.GetProperty("paidAmount").GetDecimal());
        Assert.Equal(700_000m, data.GetProperty("outstandingAmount").GetDecimal());
        Assert.Equal("PartiallyPaid", data.GetProperty("paymentStatus").GetString());
        var payment = Assert.Single(data.GetProperty("payments").EnumerateArray());
        Assert.Equal("2026-10-25", payment.GetProperty("paymentDate").GetString());
        Assert.Equal("Trả trước", payment.GetProperty("note").GetString());

        await using var db = factory.Postgres.CreateDbContext();
        var paymentId = payment.GetProperty("id").GetGuid();
        var stored = await db.Payments.IgnoreQueryFilters().SingleAsync(p => p.Id == paymentId, ct);
        Assert.NotEqual(Guid.Empty, stored.RequestId);
        var actions = await db.AuditLogs.IgnoreQueryFilters()
            .Where(l => l.EntityId == saleId || l.EntityId == paymentId)
            .Select(l => l.Action)
            .ToListAsync(ct);
        Assert.Equal([AuditActions.PaymentCreate, AuditActions.SaleCreate], actions.Order());
    }

    [Fact(DisplayName = "BR-SAL-08: khách trả đủ bằng thành tiền thì giao dịch Đã thanh toán")]
    public async Task Create_InitialPaymentEqualsRevenue_IsPaid()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await ArrangeSeasonAsync(factory, SeasonStatus.InProgress, ct);
        await CreateHarvestAsync(factory.Postgres, household, season.Id, 500m, ct);

        var response = await factory.CreateClientFor(household.Owner)
            .PostAsJsonAsync(SalesPath, WithInitialPayment(Create(season.Id), 1_200_000m), ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Paid", (await response.ReadJsonAsync(ct)).GetProperty("data").GetProperty("paymentStatus").GetString());
    }

    [Fact(DisplayName = "BR-SAL-08: số tiền vượt thành tiền trả PAYMENT_EXCEEDS_OUTSTANDING, không lưu giao dịch bán lẫn thanh toán")]
    public async Task Create_InitialPaymentExceedsRevenue_SavesNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await ArrangeSeasonAsync(factory, SeasonStatus.InProgress, ct);
        await CreateHarvestAsync(factory.Postgres, household, season.Id, 500m, ct);

        var response = await factory.CreateClientFor(household.Owner)
            .PostAsJsonAsync(SalesPath, WithInitialPayment(Create(season.Id), 1_200_000.01m), ct);

        var body = await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.PaymentExceedsOutstanding, ct);
        // Số tiền trong câu lỗi viết kiểu Việt Nam (dấu chấm ngăn hàng nghìn), không theo ngôn ngữ của máy chủ.
        Assert.Equal("Số tiền khách trả ngay 1.200.000 ₫ vượt thành tiền 1.200.000 ₫.", body.GetProperty("detail").GetString());
        await using var db = factory.Postgres.CreateDbContext();
        Assert.False(await db.Sales.IgnoreQueryFilters().AnyAsync(s => s.SeasonId == season.Id, ct));
        Assert.False(await db.Payments.IgnoreQueryFilters().AnyAsync(p => p.HouseholdId == household.Household.Id, ct));
    }

    [Fact(DisplayName = "BR-SAL-08: số tiền khách trả ngay bằng 0 trả VALIDATION_ERROR ở trường initialPayment.amount")]
    public async Task Create_InitialPaymentZero_ReturnsValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await ArrangeSeasonAsync(factory, SeasonStatus.InProgress, ct);

        var response = await factory.CreateClientFor(household.Owner)
            .PostAsJsonAsync(SalesPath, WithInitialPayment(Create(season.Id), 0m), ct);

        var body = await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
        Assert.True(body.GetProperty("errors").TryGetProperty("initialPayment.amount", out _));
    }

    [Fact(DisplayName = "BR-SAL-08, BR-GEN-10: gửi lại cùng requestId của giao dịch bán không tạo thêm thanh toán")]
    public async Task Create_SameRequestIdTwice_CreatesOnePayment()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await ArrangeSeasonAsync(factory, SeasonStatus.InProgress, ct);
        await CreateHarvestAsync(factory.Postgres, household, season.Id, 500m, ct);
        var client = factory.CreateClientFor(household.Owner);
        var body = WithInitialPayment(Create(season.Id, requestId: Guid.CreateVersion7()), 300_000m);

        var first = await client.PostAsJsonAsync(SalesPath, body, ct);
        var second = await client.PostAsJsonAsync(SalesPath, body, ct);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var firstId = (await first.ReadJsonAsync(ct)).GetProperty("data").GetProperty("id").GetGuid();
        var secondData = (await second.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal(firstId, secondData.GetProperty("id").GetGuid());
        Assert.Equal(300_000m, secondData.GetProperty("paidAmount").GetDecimal());
        await using var db = factory.Postgres.CreateDbContext();
        Assert.Equal(1, await db.Payments.IgnoreQueryFilters().CountAsync(p => p.SaleId == firstId, ct));
    }

    [Fact(DisplayName = "TC-24: gửi lại sau khi mất phản hồi chỉ trừ tồn và ghi thanh toán một lần")]
    public async Task TC24_RetryAfterLostResponse_DeductsStockAndRecordsPaymentOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await ArrangeSeasonAsync(factory, SeasonStatus.InProgress, ct);
        await CreateHarvestAsync(factory.Postgres, household, season.Id, 100m, ct);
        var client = factory.CreateClientFor(household.Owner);
        var body = WithInitialPayment(Create(season.Id, requestId: Guid.CreateVersion7()), 300_000m);

        // Máy chủ đã ghi giao dịch nhưng bên gửi chưa nhận được mã giao dịch.
        using (var first = await client.PostAsJsonAsync(SalesPath, body, ct))
        {
            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        }

        var retry = await client.PostAsJsonAsync(SalesPath, body, ct);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        var id = (await retry.ReadJsonAsync(ct)).GetProperty("data").GetProperty("id").GetGuid();
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        Assert.Equal(id, (await db.Sales.SingleAsync(ct)).Id);
        Assert.Equal(300_000m, (await db.Payments.SingleAsync(p => p.SaleId == id, ct)).Amount);
        var stock = await client.GetAsync($"/api/produce-stock?seasonId={season.Id}&qualityGrade=Grade1&onlyPositive=false", ct);
        var row = Assert.Single((await stock.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray());
        Assert.Equal(100m, row.GetProperty("totalSold").GetDecimal());
        Assert.Equal(0m, row.GetProperty("quantity").GetDecimal());
    }

    // Thêm trường initialPayment vào thân yêu cầu tạo giao dịch bán của SaleTestData.Create.
    private static Dictionary<string, object?> WithInitialPayment(object create, decimal amount, string? note = null)
    {
        var body = create.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(create));
        body["initialPayment"] = new { amount, note };
        return body;
    }
}
