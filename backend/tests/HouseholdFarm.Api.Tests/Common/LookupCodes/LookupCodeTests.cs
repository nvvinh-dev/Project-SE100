using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.LookupCodes;
using HouseholdFarm.Api.Common.Persistence;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Data.Seed;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.FarmTasks;
using HouseholdFarm.Api.Features.Seasons;
using HouseholdFarm.Api.Tests.Features.Expenses;
using HouseholdFarm.Api.Tests.Features.FarmTasks;
using HouseholdFarm.Api.Tests.Features.Sales;
using HouseholdFarm.Api.Tests.Features.Supplies;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace HouseholdFarm.Api.Tests.Common.LookupCodes;

/// <summary>Mã tra cứu: dạng mã, bộ cấp mã, các luồng tạo bản ghi và cấp bù dữ liệu cũ (NFR-19, BR-GEN-15, TC-32, TC-33, TC-37).</summary>
public partial class LookupCodeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string SeasonsPath = "/api/seasons";

    // 10 giờ sáng 17/12/2026 giờ Việt Nam.
    private static readonly DateTimeOffset _dec17 = new(2026, 12, 17, 3, 0, 0, TimeSpan.Zero);

    [Theory(DisplayName = "TC-37: rollback giao dịch xuất trả lại cả dãy số, chỉ giữ mã đã commit")]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    public async Task TC37_CreateStockOut_Rollback_RestoresCounterAndReusesNumbers(bool hasCounter, int count)
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var owner = TestCurrentUser.For(household.Owner);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        var supply = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);
        var now = _dec17.AddDays(1);
        var date = new DateOnly(2026, 12, 18);

        StockTransaction StockOut(Guid requestId) => new()
        {
            SupplyId = supply.Id,
            SeasonId = season.Id,
            Type = StockTransactionType.Out,
            TransactionDate = date,
            Quantity = -1m,
            RequestId = requestId,
        };

        if (hasCounter)
        {
            await using var seed = CreateDbContext(now, owner);
            seed.StockTransactions.Add(StockOut(Guid.CreateVersion7()));
            await seed.SaveChangesAsync(ct);
        }

        var initial = hasCounter ? 1 : 0;
        async Task CheckStoredAsync(int total)
        {
            await using var check = CreateDbContext(now, owner);
            var counter = await check.LookupCodeCounters
                .Where(c => c.Prefix == LookupCodePrefix.StockOut && c.DateKey == date)
                .Select(c => (int?)c.LastNumber).SingleOrDefaultAsync(ct);
            Assert.Equal(total == 0 ? (int?)null : total, counter);
            var codes = await check.StockTransactions.OrderBy(t => t.Code).Select(t => t.Code).ToListAsync(ct);
            Assert.Equal(Enumerable.Range(1, total).Select(n => $"XK181226-{n:D3}"), codes);
        }

        await CheckStoredAsync(initial);
        var batch = Enumerable.Range(0, count).Select(_ => StockOut(Guid.CreateVersion7())).ToArray();
        await using (var db = CreateDbContext(now, owner))
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            db.StockTransactions.AddRange(batch);
            await db.SaveChangesAsync(ct);
            Assert.Equal(Enumerable.Range(initial + 1, count).Select(n => $"XK181226-{n:D3}"), batch.Select(t => t.Code));
            await transaction.RollbackAsync(ct);
        }

        await CheckStoredAsync(initial);
        await using (var db = CreateDbContext(now, owner))
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var retry = batch.Select(t => StockOut(t.RequestId)).ToArray();
            db.StockTransactions.AddRange(retry);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            Assert.Equal(batch.Select(t => t.Code), retry.Select(t => t.Code));
        }

        await CheckStoredAsync(initial + count);
    }

    [Theory(DisplayName = "BR-GEN-15: lỗi khóa ngoại khi commit giải phóng giao dịch và trả lại số")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveChanges_DeferredConstraintFails_ReleasesOwnedTransactionAndNumber(bool useAsync)
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        await using var db = CreateDbContext(_dec17, TestCurrentUser.Anonymous);
        // Khách hợp lệ để mở giao dịch cấp mã, dòng đếm của hộ không tồn tại chỉ lỗi lúc commit.
        var customer = new Customer
        {
            HouseholdId = household.Household.Id,
            CreatedById = household.Owner.Id,
            Name = "Khách thử",
            Status = RecordStatus.Active,
        };
        db.Customers.Add(customer);
        db.LookupCodeCounters.Add(new LookupCodeCounter
        {
            HouseholdId = Guid.CreateVersion7(),
            Prefix = "KH",
            DateKey = new DateOnly(2026, 12, 17),
            LastNumber = 1,
        });

        var error = useAsync
            ? await Assert.ThrowsAsync<PostgresException>(() => db.SaveChangesAsync(ct))
            : Assert.Throws<PostgresException>(() => db.SaveChanges());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        Assert.Equal("fk_lookup_code_counters_households_household_id", error.ConstraintName);
        Assert.Null(db.Database.CurrentTransaction);
        await using (var next = await db.Database.BeginTransactionAsync(ct))
        {
            await next.RollbackAsync(ct);
        }

        Assert.Equal("KH171226-001", customer.Code);
        var owner = TestCurrentUser.For(household.Owner);
        await using var check = CreateDbContext(_dec17, owner);
        Assert.False(await check.Customers.AnyAsync(ct));
        Assert.False(await check.LookupCodeCounters.AnyAsync(c => c.Prefix == LookupCodePrefix.Customer, ct));

        var retry = await AddCustomerAsync(_dec17, owner, "Khách thử lại", ct);
        Assert.Equal(customer.Code, retry.Code);
        Assert.Equal(retry.Id, (await check.Customers.SingleAsync(ct)).Id);
        Assert.Equal(1, (await check.LookupCodeCounters.SingleAsync(c => c.Prefix == LookupCodePrefix.Customer, ct)).LastNumber);
    }

    [Fact(DisplayName = "BR-GEN-15: cấp mã không làm mất chỉ mục theo hộ của toàn bộ tài khoản")]
    public async Task Migration_KeepsUnfilteredHouseholdIndexOnUsers()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = factory.Postgres.CreateDbContext();
        var found = await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM pg_index i
                WHERE i.indrelid = 'asp_net_users'::regclass
                  AND i.indpred IS NULL AND i.indisvalid AND i.indnkeyatts = 1
                  AND pg_get_indexdef(i.indexrelid, 1, true) = 'household_id'
            ) AS "Value"
            """).SingleAsync(ct);
        Assert.True(found);
    }

    [Theory(DisplayName = "BR-GEN-15: mã gồm tiền tố, ngày ddMMyy, số thứ tự tối thiểu 3 chữ số, quá 999 thì dài thêm")]
    [InlineData(1, "MV171226-001")]
    [InlineData(42, "MV171226-042")]
    [InlineData(999, "MV171226-999")]
    [InlineData(1000, "MV171226-1000")]
    public void Format_PadsNumberToThreeDigits(int number, string expected)
    {
        Assert.Equal(expected, LookupCode.Format(LookupCodePrefix.Season, new DateOnly(2026, 12, 17), number));
    }

    [Fact(DisplayName = "TC-32: mùa vụ nhận MV + ngày tạo + số thứ tự theo hộ; tạo cùng lúc không trùng; mùa vụ đã hủy giữ mã; ngày mới, hộ khác bắt đầu từ 001")]
    public async Task TC32_CreateSeasons_NumbersPerHouseholdPrefixAndDay()
    {
        var ct = TestContext.Current.CancellationToken;
        var householdA = await ArrangeSeasonHouseholdAsync(ct);
        await using var appDec17 = AppAt(_dec17);
        var clientA = ClientFor(appDec17, householdA.Owner);

        // (a) Hai mùa vụ ngày 17/12/2026.
        var first = await CreateSeasonAsync(clientA, householdA, ct);
        var second = await CreateSeasonAsync(clientA, householdA, ct);
        Assert.Equal("MV171226-001", await SeasonCodeAsync(first, ct));
        Assert.Equal("MV171226-002", await SeasonCodeAsync(second, ct));

        // (b) Nhiều người cùng lúc tạo mùa vụ: mỗi mùa vụ một mã khác nhau, không bỏ số nào vì không yêu cầu nào thất bại.
        var parallel = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CreateSeasonAsync(clientA, householdA, ct)));
        var parallelCodes = new List<string>();
        foreach (var id in parallel)
        {
            parallelCodes.Add(await SeasonCodeAsync(id, ct));
        }

        Assert.Equal(["MV171226-003", "MV171226-004", "MV171226-005", "MV171226-006", "MV171226-007"], parallelCodes.Order());

        // (c) Hủy một mùa vụ rồi tạo thêm: mùa vụ đã hủy giữ mã, mùa vụ mới nhận số kế tiếp.
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(householdA.Owner)))
        {
            var season = await db.Seasons.SingleAsync(s => s.Id == second, ct);
            season.Status = SeasonStatus.Cancelled;
            await db.SaveChangesAsync(ct);
        }

        var afterCancel = await CreateSeasonAsync(clientA, householdA, ct);
        Assert.Equal("MV171226-002", await SeasonCodeAsync(second, ct));
        Assert.Equal("MV171226-008", await SeasonCodeAsync(afterCancel, ct));

        // (d) Mùa vụ tạo ngày 18/12/2026.
        await using var appDec18 = AppAt(_dec17.AddDays(1));
        var nextDay = await CreateSeasonAsync(ClientFor(appDec18, householdA.Owner), householdA, ct);
        Assert.Equal("MV181226-001", await SeasonCodeAsync(nextDay, ct));

        // (e) Hộ B tạo mùa vụ ngày 17/12/2026.
        var householdB = await ArrangeSeasonHouseholdAsync(ct);
        var otherHousehold = await CreateSeasonAsync(ClientFor(appDec17, householdB.Owner), householdB, ct);
        Assert.Equal("MV171226-001", await SeasonCodeAsync(otherHousehold, ct));
    }

    [Fact(DisplayName = "BR-GEN-15: ngày trong mã là ngày tạo theo giờ Việt Nam, đổi đúng lúc 0 giờ Việt Nam (17 giờ UTC)")]
    public async Task Create_AroundVietnamMidnight_UsesVietnamDate()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var owner = TestCurrentUser.For(household.Owner);

        var beforeMidnight = await AddCustomerAsync(new DateTimeOffset(2026, 12, 16, 16, 59, 59, TimeSpan.Zero), owner, "Khách A", ct);
        var atMidnight = await AddCustomerAsync(new DateTimeOffset(2026, 12, 16, 17, 0, 0, TimeSpan.Zero), owner, "Khách B", ct);

        Assert.Equal("KH161226-001", beforeMidnight.Code);
        Assert.Equal("KH171226-001", atMidnight.Code);
        // Ngày tạo và phần ngày trong mã chốt cùng một thời điểm.
        Assert.Equal(new DateTime(2026, 12, 16, 17, 0, 0, DateTimeKind.Utc), atMidnight.CreatedAt);
    }

    [Fact(DisplayName = "BR-GEN-15: nhiều lần lưu song song trong một hộ, cùng ngày, nhận đủ dãy số liên tiếp, không trùng")]
    public async Task Create_Concurrently_GivesDistinctSequentialNumbers()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var owner = TestCurrentUser.For(household.Owner);

        var customers = await Task.WhenAll(Enumerable.Range(1, 12)
            .Select(i => AddCustomerAsync(_dec17, owner, $"Khách song song {i}", ct)));

        var expected = Enumerable.Range(1, 12).Select(n => LookupCode.Format("KH", new DateOnly(2026, 12, 17), n));
        Assert.Equal(expected.Order(), customers.Select(c => c.Code).Order());
    }

    [Fact(DisplayName = "BR-GEN-15: số thứ tự quá 999 thì tiếp tục 1000, không quay vòng")]
    public async Task Create_AfterNumber999_ContinuesWith1000()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        await using (var db = factory.Postgres.CreateDbContext())
        {
            db.LookupCodeCounters.Add(new LookupCodeCounter
            {
                HouseholdId = household.Household.Id,
                Prefix = LookupCodePrefix.Customer,
                DateKey = new DateOnly(2026, 12, 17),
                LastNumber = 999,
            });
            await db.SaveChangesAsync(ct);
        }

        var customer = await AddCustomerAsync(_dec17, TestCurrentUser.For(household.Owner), "Khách thứ 1000", ct);

        Assert.Equal("KH171226-1000", customer.Code);
    }

    [Fact(DisplayName = "BR-GEN-15: mã do hệ thống cấp, bỏ giá trị gán sẵn; sửa bản ghi không đổi được mã")]
    public async Task Code_IgnoresPresetValueAndCannotBeChanged()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var owner = TestCurrentUser.For(household.Owner);

        await using (var db = CreateDbContext(_dec17, owner))
        {
            db.Customers.Add(new Customer { Code = "KH-TU-DAT", Name = "Khách tự đặt mã", Status = RecordStatus.Active });
            await db.SaveChangesAsync(ct);
        }

        await using (var db = CreateDbContext(_dec17.AddDays(2), owner))
        {
            var customer = await db.Customers.SingleAsync(c => c.Name == "Khách tự đặt mã", ct);
            Assert.Equal("KH171226-001", customer.Code);

            customer.Code = "KH999999-999";
            customer.Name = "Khách đổi tên";
            await db.SaveChangesAsync(ct);
        }

        await using var check = factory.Postgres.CreateDbContext(owner);
        var stored = await check.Customers.SingleAsync(c => c.Name == "Khách đổi tên", ct);
        Assert.Equal("KH171226-001", stored.Code);
    }

    [Fact(DisplayName = "BR-GEN-15: Thành viên hộ, Nhân công nhận mã TV, giữ mã khi đổi vai trò; Chủ hộ, Quản trị hệ thống không có mã")]
    public async Task HouseholdUsers_GetTvCode_KeptOnRoleChange()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var admin = await factory.CreateSystemAdminAsync(ct);

        await using var db = factory.Postgres.CreateDbContext();
        var users = await db.Users.Where(u => u.HouseholdId == household.Household.Id).ToListAsync(ct);
        Assert.Null(users.Single(u => u.Role == UserRole.Owner).Code);
        Assert.Null((await db.Users.SingleAsync(u => u.Id == admin.Id, ct)).Code);

        var coded = users.Where(u => u.Role is UserRole.Member or UserRole.Worker).ToList();
        Assert.Equal(3, coded.Count);
        Assert.All(coded, u => Assert.Matches(CodePattern("TV"), u.Code));
        Assert.Equal(3, coded.Select(u => u.Code).Distinct().Count());

        var member = coded.Single(u => u.Id == household.Member.Id);
        var memberCode = member.Code;
        member.Role = UserRole.Worker;
        await db.SaveChangesAsync(ct);

        await using var check = factory.Postgres.CreateDbContext();
        Assert.Equal(memberCode, (await check.Users.SingleAsync(u => u.Id == member.Id, ct)).Code);
    }

    [Fact(DisplayName = "BR-GEN-10, BR-GEN-15: gửi lại cùng requestId trả cùng bản ghi, cùng mã, không tốn số; Correct không đổi mã")]
    public async Task Expense_ResentAndCorrected_KeepsSameCode()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var client = factory.CreateClientFor(household.Owner);
        var requestId = Guid.CreateVersion7();

        var firstResponse = await client.PostAsJsonAsync(
            ExpenseTestData.ExpensesPath, ExpenseTestData.Create(seasonId: null, requestId: requestId), ct);
        var resentResponse = await client.PostAsJsonAsync(
            ExpenseTestData.ExpensesPath, ExpenseTestData.Create(seasonId: null, requestId: requestId), ct);

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, resentResponse.StatusCode);
        var first = (await firstResponse.ReadJsonAsync(ct)).GetProperty("data");
        var resent = (await resentResponse.ReadJsonAsync(ct)).GetProperty("data");
        var expenseId = first.GetProperty("id").GetGuid();
        Assert.Equal(expenseId, resent.GetProperty("id").GetGuid());

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var code = (await db.Expenses.SingleAsync(e => e.Id == expenseId, ct)).Code;
        Assert.Equal(code, first.GetProperty("code").GetString());
        Assert.Equal(code, resent.GetProperty("code").GetString());
        Assert.Equal(1, await db.Expenses.CountAsync(e => e.RequestId == requestId, ct));
        Assert.Matches(CodePattern("CP"), code);
        Assert.EndsWith("-001", code);
        Assert.Equal(1, await db.LookupCodeCounters.Where(c => c.Prefix == "CP").SumAsync(c => c.LastNumber, ct));

        var correctResponse = await client.PostAsJsonAsync(
            $"{ExpenseTestData.ExpensesPath}/{expenseId}/correct",
            ExpenseTestData.Correct(first.GetProperty("version").GetUInt32(), seasonId: null, amount: 200_000m),
            ct);
        Assert.Equal(HttpStatusCode.OK, correctResponse.StatusCode);

        await using var check = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var corrected = await check.Expenses.SingleAsync(e => e.Id == expenseId, ct);
        Assert.Equal(200_000m, corrected.Amount);
        Assert.Equal(code, corrected.Code);
    }

    [Fact(DisplayName = "BR-GEN-15: giao dịch bán nhận mã BH, thanh toán đầu tạo cùng lúc nhận mã TT riêng")]
    public async Task Sale_WithInitialPayment_GetsBhAndTtCodes()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await SaleTestData.ArrangeSeasonAsync(factory, SeasonStatus.InProgress, ct);
        await SaleTestData.CreateHarvestAsync(factory.Postgres, household, season.Id, 500m, ct);
        var create = SaleTestData.Create(season.Id);
        var body = create.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(create));
        body["initialPayment"] = new { amount = 500_000m, note = (string?)null };

        var response = await factory.CreateClientFor(household.Owner).PostAsJsonAsync(SaleTestData.SalesPath, body, ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        var saleId = data.GetProperty("id").GetGuid();
        var paymentId = data.GetProperty("payments")[0].GetProperty("id").GetGuid();
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        Assert.Matches(CodePattern("BH"), (await db.Sales.SingleAsync(s => s.Id == saleId, ct)).Code);
        Assert.Matches(CodePattern("TT"), (await db.Payments.SingleAsync(p => p.Id == paymentId, ct)).Code);
        // Phiếu thu hoạch tạo khi chuẩn bị dữ liệu cũng có mã TH.
        Assert.All(await db.HarvestRecords.Select(h => h.Code).ToListAsync(ct), c => Assert.Matches(CodePattern("TH"), c));
    }

    [Fact(DisplayName = "BR-GEN-15, BR-TSK-10: nhập NK, điều chỉnh DC, xuất từ công việc XK; sửa lượng vật tư hủy giao dịch cũ (giữ mã) và tạo XK mới")]
    public async Task StockTransactions_UsePrefixByType_AndReissueGetsNewCode()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        var supply = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);
        var stockIn = await SupplyTestData.CreateTransactionAsync(
            factory.Postgres, household, supply, StockTransactionType.In, 50m, ct, unitCost: 10_000m);
        var adjustment = await SupplyTestData.CreateTransactionAsync(
            factory.Postgres, household, supply, StockTransactionType.Adjustment, -2m, ct, unitCost: 10_000m);
        var task = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 10, 10), ct, supplies: (supply, 10m, null, null));
        var client = factory.CreateClientFor(household.Owner);

        var doneResponse = await client.PostAsJsonAsync(
            $"/api/farm-tasks/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done, new DateOnly(2026, 10, 11), 60, null, null,
                [new FarmTaskActualSupplyInput(supply.Id, 10m)], null, task.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, doneResponse.StatusCode);
        var done = (await doneResponse.ReadJsonAsync(ct)).GetProperty("data");
        var firstOutId = done.GetProperty("supplyUsages")[0].GetProperty("stockTransactionId").GetGuid();

        var fixResponse = await client.PostAsJsonAsync(
            $"/api/farm-tasks/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done, new DateOnly(2026, 10, 11), 60, null, null,
                [new FarmTaskActualSupplyInput(supply.Id, 6m)], "Nhập sai số lượng", done.GetProperty("version").GetUInt32()),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, fixResponse.StatusCode);
        var secondOutId = (await fixResponse.ReadJsonAsync(ct)).GetProperty("data")
            .GetProperty("supplyUsages")[0].GetProperty("stockTransactionId").GetGuid();

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var transactions = await db.StockTransactions.ToDictionaryAsync(t => t.Id, ct);
        Assert.Matches(CodePattern("NK"), transactions[stockIn.Id].Code);
        Assert.Matches(CodePattern("DC"), transactions[adjustment.Id].Code);
        Assert.NotNull(transactions[firstOutId].VoidedAt);
        Assert.Matches(CodePattern("XK"), transactions[firstOutId].Code);
        Assert.Matches(CodePattern("XK"), transactions[secondOutId].Code);
        Assert.NotEqual(transactions[firstOutId].Code, transactions[secondOutId].Code);
        Assert.Matches(CodePattern("CV"), (await db.FarmTasks.SingleAsync(t => t.Id == task.Id, ct)).Code);
    }

    [Fact(DisplayName = "BR-GEN-15: tạo công việc lặp cấp mỗi công việc một mã CV liên tiếp trong cùng lần lưu")]
    public async Task RecurringFarmTasks_GetSequentialCodes()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Planned, ct);

        var response = await factory.CreateClientFor(household.Owner).PostAsJsonAsync(
            "/api/farm-tasks",
            new CreateFarmTaskRequest(
                season.Id, FarmTaskType.Watering, null, new DateOnly(2027, 1, 1), household.Owner.Id, 45, "Tưới định kỳ", [],
                RecurrenceIntervalDays: 7),
            FarmTaskTestData.JsonOptions,
            ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var codes = await db.FarmTasks.Where(t => t.SeasonId == season.Id).OrderBy(t => t.ScheduledDate).Select(t => t.Code).ToListAsync(ct);
        Assert.Equal(3, codes.Count);
        Assert.All(codes, c => Assert.Matches(CodePattern("CV"), c));
        // Cấp theo thứ tự công việc được thêm (theo ngày dự kiến), số liên tiếp.
        Assert.Equal(["-001", "-002", "-003"], codes.Select(c => c[^4..]));
    }

    [Fact(DisplayName = "BR-GEN-15: dữ liệu mẫu tạo trên database trống có đủ mã tra cứu, duy nhất trong hộ, đúng tiền tố")]
    public async Task Seed_EmptyDatabase_EveryRecordHasLookupCode()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await CreateEmptyDatabaseAsync(ct);
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = connectionString })));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync(ct);
            Assert.True(await scope.ServiceProvider.GetRequiredService<DevDataSeeder>().SeedAsync(ct));
        }

        await using var check = app.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<AppDbContext>();
        var records = new List<(Guid HouseholdId, string Code, string Prefix)>();
        records.AddRange((await db.Crops.IgnoreQueryFilters().ToListAsync(ct)).Select(e => (e.HouseholdId, e.Code, "CT")));
        records.AddRange((await db.Seasons.IgnoreQueryFilters().ToListAsync(ct)).Select(e => (e.HouseholdId, e.Code, "MV")));
        records.AddRange((await db.FarmTasks.IgnoreQueryFilters().ToListAsync(ct)).Select(e => (e.HouseholdId, e.Code, "CV")));
        records.AddRange((await db.HarvestRecords.IgnoreQueryFilters().ToListAsync(ct)).Select(e => (e.HouseholdId, e.Code, "TH")));
        records.AddRange((await db.StockTransactions.IgnoreQueryFilters().ToListAsync(ct)).Select(e => (e.HouseholdId, e.Code,
            e.Type switch { StockTransactionType.In => "NK", StockTransactionType.Out => "XK", _ => "DC" })));
        records.AddRange((await db.Sales.IgnoreQueryFilters().ToListAsync(ct)).Select(e => (e.HouseholdId, e.Code, "BH")));
        records.AddRange((await db.Payments.IgnoreQueryFilters().ToListAsync(ct)).Select(e => (e.HouseholdId, e.Code, "TT")));
        records.AddRange((await db.Expenses.IgnoreQueryFilters().ToListAsync(ct)).Select(e => (e.HouseholdId, e.Code, "CP")));
        records.AddRange((await db.Customers.IgnoreQueryFilters().ToListAsync(ct)).Select(e => (e.HouseholdId, e.Code, "KH")));

        Assert.NotEmpty(records);
        Assert.All(records, r => Assert.Matches(CodePattern(r.Prefix), r.Code));
        Assert.Equal(records.Count, records.Select(r => (r.HouseholdId, r.Code)).Distinct().Count());
        Assert.Contains(records, r => r.Prefix == "MV");
        Assert.Contains(records, r => r.Prefix == "XK");

        var users = await db.Users.ToListAsync(ct);
        Assert.All(users.Where(u => u.Role is UserRole.Member or UserRole.Worker), u => Assert.Matches(CodePattern("TV"), u.Code));
        Assert.All(users.Where(u => u.Role is UserRole.Owner or UserRole.SystemAdmin), u => Assert.Null(u.Code));
    }

    [Fact(DisplayName = "TC-33: migration cấp bù mã cho dữ liệu cũ theo ngày giờ Việt Nam, ghi bộ đếm để mã cấp sau nối tiếp")]
    public async Task TC33_Migration_BackfillsCodesByVietnamDate()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await CreateEmptyDatabaseAsync(ct);
        var householdId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var lateExpenseId = Guid.CreateVersion7();
        var earlyExpenseId = Guid.CreateVersion7();
        // Hai Nhân công cùng thời điểm tạo: thứ tự theo id.
        var workerLowId = Guid.Parse("00000000-0000-7000-8000-000000000001");
        var workerHighId = Guid.Parse("ffffffff-ffff-7fff-bfff-ffffffffffff");

        await using (var db = CreateDbContext(_dec17, TestCurrentUser.Anonymous, connectionString))
        {
            await db.GetService<IMigrator>().MigrateAsync("20261023160726_InitialCreate", ct);
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO households (id, code, name, production_address, allow_negative_stock, allow_overlapping_seasons, created_at)
                VALUES ({householdId}, 'HH900001', 'Hộ dữ liệu cũ', 'Ấp 1', false, false, '2026-12-01T00:00:00Z');
                """,
                ct);
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO asp_net_users (id, household_id, full_name, role, can_manage_stock, can_manage_finance, can_close_season,
                    is_locked, created_at, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count)
                VALUES
                    ({ownerId}, {householdId}, 'Chủ hộ cũ', 'Owner', false, false, false, false, '2026-12-01T00:00:00Z', false, false, false, true, 0),
                    ({workerHighId}, {householdId}, 'Nhân công B', 'Worker', false, false, false, false, '2026-12-16T18:00:00Z', false, false, false, true, 0),
                    ({workerLowId}, {householdId}, 'Nhân công A', 'Worker', false, false, false, false, '2026-12-16T18:00:00Z', false, false, false, true, 0);
                """,
                ct);
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO expenses (id, household_id, category, amount, expense_date, request_id, created_at, created_by_id)
                VALUES
                    ({lateExpenseId}, {householdId}, 'Labor', 100000, '2026-12-16', {Guid.CreateVersion7()}, '2026-12-16T18:00:00Z', {ownerId}),
                    ({earlyExpenseId}, {householdId}, 'Labor', 50000, '2026-12-16', {Guid.CreateVersion7()}, '2026-12-16T16:30:00Z', {ownerId});
                """,
                ct);

            await db.Database.MigrateAsync(ct);
        }

        var owner = new TestCurrentUser { IsAuthenticated = true, UserId = ownerId, HouseholdId = householdId, Role = UserRole.Owner };
        await using (var db = CreateDbContext(_dec17, owner, connectionString))
        {
            var expenses = await db.Expenses.ToDictionaryAsync(e => e.Id, e => e.Code, ct);
            Assert.Equal("CP161226-001", expenses[earlyExpenseId]);
            Assert.Equal("CP171226-001", expenses[lateExpenseId]);

            var users = await db.Users.Where(u => u.HouseholdId == householdId).ToDictionaryAsync(u => u.Id, u => u.Code, ct);
            Assert.Null(users[ownerId]);
            Assert.Equal("TV171226-001", users[workerLowId]);
            Assert.Equal("TV171226-002", users[workerHighId]);

            var counters = await db.LookupCodeCounters
                .OrderBy(c => c.Prefix).ThenBy(c => c.DateKey)
                .Select(c => $"{c.Prefix} {c.DateKey:yyyy-MM-dd} {c.LastNumber}")
                .ToListAsync(ct);
            Assert.Equal(["CP 2026-12-16 1", "CP 2026-12-17 1", "TV 2026-12-17 2"], counters);

            // Chi phí tạo tiếp ngày 17/12 nối tiếp số đã cấp bù.
            db.Expenses.Add(new Expense
            {
                Category = ExpenseCategory.Labor,
                Amount = 20_000m,
                ExpenseDate = new DateOnly(2026, 12, 17),
                RequestId = Guid.CreateVersion7(),
            });
            await db.SaveChangesAsync(ct);
        }

        await using var check = CreateDbContext(_dec17, owner, connectionString);
        Assert.Contains("CP171226-002", await check.Expenses.Select(e => e.Code).ToListAsync(ct));
    }

    [GeneratedRegex(@"^[A-Z]{2}\d{6}-\d{3,}$")]
    private static partial Regex CodeShape();

    private static string CodePattern(string prefix) => $"^{prefix}\\d{{6}}-\\d{{3,}}$";

    private WebApplicationFactory<Program> AppAt(DateTimeOffset utcNow) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new FixedTimeProvider(utcNow))));

    // Token ký bằng ứng dụng chạy đồng hồ thật: bước kiểm tra hạn token xét theo giờ thật, token ký theo giờ giả đã hết hạn.
    private HttpClient ClientFor(WebApplicationFactory<Program> app, ApplicationUser user)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", factory.Services.GetRequiredService<AccessTokenIssuer>().Create(user.Id));
        return client;
    }

    private async Task<TestHousehold> ArrangeSeasonHouseholdAsync(CancellationToken ct)
    {
        var household = await factory.CreateHouseholdAsync(ct);
        await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        await TestData.CreateCropAsync(factory.Postgres, household, "Lúa ST25", ct);
        await TestData.SetAllowOverlappingSeasonsAsync(factory.Postgres, household, true, ct);
        return household;
    }

    private async Task<Guid> CreateSeasonAsync(HttpClient client, TestHousehold household, CancellationToken ct)
    {
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var plotId = await db.Plots.Select(p => p.Id).SingleAsync(ct);
        var cropId = await db.Crops.Select(c => c.Id).SingleAsync(ct);

        var response = await client.PostAsJsonAsync(
            SeasonsPath,
            new CreateSeasonRequest(plotId, cropId, new DateOnly(2026, 11, 1), new DateOnly(2027, 2, 1), 3000m),
            ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadJsonAsync(ct)).GetProperty("data").GetProperty("id").GetGuid();
    }

    private async Task<string> SeasonCodeAsync(Guid seasonId, CancellationToken ct)
    {
        await using var db = factory.Postgres.CreateDbContext();
        var code = await db.Seasons.IgnoreQueryFilters().Where(s => s.Id == seasonId).Select(s => s.Code).SingleAsync(ct);
        Assert.Matches(CodeShape(), code);
        return code;
    }

    private async Task<Customer> AddCustomerAsync(DateTimeOffset utcNow, ICurrentUser user, string name, CancellationToken ct)
    {
        await using var db = CreateDbContext(utcNow, user);
        var customer = new Customer { Name = name, Status = RecordStatus.Active };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
        return customer;
    }

    // Như PostgresFixture.CreateDbContext nhưng chọn được thời điểm và database.
    private AppDbContext CreateDbContext(DateTimeOffset utcNow, ICurrentUser user, string? connectionString = null)
    {
        var clock = TestClock.At(utcNow);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString ?? factory.Postgres.ConnectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new CommonColumnsInterceptor(user, clock), new LookupCodeInterceptor(new LookupCodeGenerator(), clock))
            .Options;
        return new AppDbContext(options, user);
    }

    // Database trống riêng trong container test, để chạy migration từ đầu mà không đụng database dùng chung của các test khác.
    private async Task<string> CreateEmptyDatabaseAsync(CancellationToken ct)
    {
        var name = $"tc33_{Guid.CreateVersion7():N}";
        await using (var connection = new NpgsqlConnection(factory.Postgres.ConnectionString))
        {
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand($"CREATE DATABASE {name}", connection);
            await command.ExecuteNonQueryAsync(ct);
        }

        return new NpgsqlConnectionStringBuilder(factory.Postgres.ConnectionString) { Database = name }.ConnectionString;
    }
}
