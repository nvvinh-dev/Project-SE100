using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Data.Seed;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace HouseholdFarm.Api.Tests.Data;

/// <summary>Dữ liệu mẫu chạy bằng <c>--seed</c>, trên database riêng chưa có hộ nào.</summary>
public class DevDataSeederTests(PostgresFixture postgres)
{
    [Fact(DisplayName = "Dữ liệu mẫu: tạo Quản trị hệ thống, hộ A và B đủ bốn tài khoản, thửa đất; tài khoản đăng nhập được bằng mật khẩu mẫu")]    public async Task Seed_EmptyDatabase_CreatesAdminHouseholdsAndPlots()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = await EmptyDatabaseFactory.CreateAsync(postgres, ct);

        Assert.True(await SeedAsync(factory, ct));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var admin = Assert.Single(await db.Users.Where(u => u.Role == UserRole.SystemAdmin).ToListAsync(ct));
        Assert.Null(admin.HouseholdId);

        var households = await db.Households.OrderBy(h => h.Code).ToListAsync(ct);
        Assert.Equal(2, households.Count);
        foreach (var household in households)
        {
            var users = await db.Users.Where(u => u.HouseholdId == household.Id).ToListAsync(ct);
            Assert.Single(users, u => u.Role == UserRole.Owner);
            Assert.Single(users, u => u.Role == UserRole.Worker);
            Assert.Single(users, u => u.Role == UserRole.Member && u.CanManageStock && u.CanManageFinance && u.CanCloseSeason);
            Assert.Single(users, u => u.Role == UserRole.Member && !u.CanManageStock && !u.CanManageFinance && !u.CanCloseSeason);
            Assert.Equal(4, users.Count);
        }

        var allUsers = await db.Users.ToListAsync(ct);
        Assert.All(allUsers, u => Assert.Matches("^09000000[0-9]{2}$", u.PhoneNumber!));
        Assert.All(allUsers, u => Assert.True(u.LockoutEnabled));
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(await userManager.CheckPasswordAsync(admin, DevDataSeeder.Password));

        // Database mới chưa có người đăng nhập nên đọc thửa bỏ qua Global Query Filter để thấy cả hai hộ.
        var plots = await db.Plots.IgnoreQueryFilters().ToListAsync(ct);
        var plotsA = plots.Where(p => p.HouseholdId == households[0].Id).ToList();
        Assert.Contains(plotsA, p => p.Status == RecordStatus.Active);
        Assert.Contains(plotsA, p => p.Status == RecordStatus.Inactive);
        Assert.Contains(plots, p => p.HouseholdId == households[1].Id);
        Assert.All(plots, p => Assert.Contains(allUsers, u => u.Id == p.CreatedById && u.HouseholdId == p.HouseholdId));
    }

    [Fact(DisplayName = "Dữ liệu mẫu: database đã có hộ thì bỏ qua, chạy lại không nhân đôi dữ liệu")]
    public async Task Seed_DatabaseWithHousehold_DoesNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = await EmptyDatabaseFactory.CreateAsync(postgres, ct);
        Assert.True(await SeedAsync(factory, ct));
        var before = await CountRowsAsync(factory, ct);

        Assert.False(await SeedAsync(factory, ct));

        Assert.Equal(before, await CountRowsAsync(factory, ct));
        Assert.Equal(2, before.Households);
        Assert.Equal(9, before.Users);
    }

    [Fact(DisplayName = "Dữ liệu mẫu: tài khoản mẫu đăng nhập được qua API, số điện thoại nhập có khoảng trắng, dấu chấm (BR-USR-01)")]
    public async Task Seed_EmptyDatabase_AccountsCanLogInThroughApi()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = await EmptyDatabaseFactory.CreateAsync(postgres, ct);
        Assert.True(await SeedAsync(factory, ct));
        var client = factory.CreateClient();

        var owner = await client.PostAsJsonAsync(LoginPath, new { phone = "0900 000 010", password = DevDataSeeder.Password }, ct);
        var worker = await client.PostAsJsonAsync(LoginPath, new { phone = "+84900.000.013", password = DevDataSeeder.Password }, ct);
        var admin = await client.PostAsJsonAsync(LoginPath, new { phone = "0900000001", password = DevDataSeeder.Password }, ct);

        Assert.Equal(HttpStatusCode.OK, owner.StatusCode);
        Assert.Equal(HttpStatusCode.OK, worker.StatusCode);
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
    }

    [Fact(DisplayName = "Dữ liệu mẫu: database không ở máy mình mà thiếu Seed:AdminPassword thì dừng, không tạo gì")]
    public async Task Seed_RemoteDatabaseWithoutAdminPassword_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = await EmptyDatabaseFactory.CreateAsync(postgres, ct, remoteHost: true);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => SeedAsync(factory, ct));

        Assert.Contains(DevDataSeeder.AdminPasswordKey, error.Message);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(0, await db.Households.CountAsync(ct));
        Assert.Equal(0, await db.Users.CountAsync(ct));
    }

    [Fact(DisplayName = "Dữ liệu mẫu: database không ở máy mình thì Quản trị dùng Seed:AdminPassword, tài khoản trong hộ dùng mật khẩu mẫu")]
    public async Task Seed_RemoteDatabaseWithAdminPassword_UsesItForAdminOnly()
    {
        var ct = TestContext.Current.CancellationToken;
        const string adminPassword = "QuanTriRieng2026";
        await using var factory = await EmptyDatabaseFactory.CreateAsync(postgres, ct, remoteHost: true, adminPassword);

        Assert.True(await SeedAsync(factory, ct));

        var client = factory.CreateClient();
        var adminWithSample = await client.PostAsJsonAsync(LoginPath, new { phone = "0900000001", password = DevDataSeeder.Password }, ct);
        var adminWithOwn = await client.PostAsJsonAsync(LoginPath, new { phone = "0900000001", password = adminPassword }, ct);
        var owner = await client.PostAsJsonAsync(LoginPath, new { phone = "0900000010", password = DevDataSeeder.Password }, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, adminWithSample.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminWithOwn.StatusCode);
        Assert.Equal(HttpStatusCode.OK, owner.StatusCode);
    }

    [Fact(DisplayName = "Dữ liệu mẫu: hộ A đủ tình huống demo, các giá trị tính đọc qua API; hộ B không thấy dữ liệu của hộ A")]
    public async Task Seed_EmptyDatabase_HouseholdAHasDemoScenarios()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = await EmptyDatabaseFactory.CreateAsync(postgres, ct);
        Assert.True(await SeedAsync(factory, ct));
        var ownerA = await LoginAsync(factory, "0900000010", ct);

        // Mùa vụ đủ 4 trạng thái; ít nhất 2 mùa đã chốt cùng cây trên cùng thửa để so sánh mùa trước.
        var seasons = await GetItemsAsync(ownerA, "/api/seasons?pageSize=100", ct);
        Assert.Equal(
            ["Cancelled", "Closed", "InProgress", "Planned"],
            seasons.Select(s => s.GetProperty("status").GetString()).Distinct().Order());
        var closed = seasons.Where(s => s.GetProperty("status").GetString() == "Closed").ToList();
        Assert.Contains(
            closed.GroupBy(s => (s.GetProperty("plotId").GetGuid(), s.GetProperty("cropId").GetGuid())),
            g => g.Count() >= 2);

        // Thời điểm chốt, hủy theo ngày của từng vụ, không phải lúc chạy seed, để báo cáo lọc theo kỳ đúng (BR-RPT-13).
        foreach (var season in seasons.Where(s => s.GetProperty("status").GetString() is "Closed" or "Cancelled"))
        {
            var response = await ownerA.GetAsync($"/api/seasons/{season.GetProperty("id").GetGuid()}", ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var detail = (await response.ReadJsonAsync(ct)).GetProperty("data");
            var endedAt = detail.GetProperty(season.GetProperty("status").GetString() == "Closed" ? "closedAt" : "cancelledAt").GetDateTime();
            var expectedHarvestDate = DateOnly.Parse(detail.GetProperty("expectedHarvestDate").GetString()!);
            Assert.True(DateOnly.FromDateTime(endedAt) <= expectedHarvestDate.AddDays(30));
        }

        // Công việc đủ trạng thái, có việc trễ hạn, nhóm việc lặp, việc xong chưa ghi vật tư.
        var tasks = await GetItemsAsync(ownerA, "/api/farm-tasks?pageSize=100", ct);
        Assert.Equal(
            ["Cancelled", "Done", "Pending", "WaitingForSupply"],
            tasks.Select(t => t.GetProperty("status").GetString()).Distinct().Order());
        Assert.Contains(tasks, t => t.GetProperty("isOverdue").GetBoolean());
        Assert.Contains(tasks, t => t.GetProperty("hasUnrecordedSupplyUsage").GetBoolean());
        Assert.Contains(
            tasks.Where(t => t.GetProperty("recurrenceGroupId").ValueKind != JsonValueKind.Null)
                .GroupBy(t => t.GetProperty("recurrenceGroupId").GetGuid()),
            g => g.Count() >= 2);

        // Kho: vật tư dưới ngưỡng; giao dịch nhập, xuất, điều chỉnh.
        var supplies = await GetItemsAsync(ownerA, "/api/supplies?pageSize=100", ct);
        Assert.Contains(
            supplies,
            s => s.GetProperty("stockQuantity").GetDecimal() < s.GetProperty("minStockLevel").GetDecimal());
        Assert.All(supplies, s => Assert.True(s.GetProperty("stockQuantity").GetDecimal() >= 0));
        var transactions = await GetItemsAsync(ownerA, "/api/stock-transactions?pageSize=100", ct);
        Assert.Equal(
            ["Adjustment", "In", "Out"],
            transactions.Select(t => t.GetProperty("type").GetString()).Distinct().Order());

        // Thu hoạch đủ ba loại chất lượng, có điều chỉnh tồn nông sản.
        var harvests = await GetItemsAsync(ownerA, "/api/harvest-records?pageSize=100", ct);
        Assert.Equal(
            ["Grade1", "Grade2", "Grade3"],
            harvests.Select(h => h.GetProperty("qualityGrade").GetString()).Distinct().Order());
        Assert.NotEmpty(await GetItemsAsync(ownerA, "/api/produce-stock-adjustments?pageSize=100", ct));

        // Bán hàng đủ ba trạng thái thanh toán; chi phí nhiều nhóm, có chi phí chung và khoản đã hủy.
        var sales = await GetItemsAsync(ownerA, "/api/sales?pageSize=100", ct);
        Assert.Equal(
            ["Paid", "PartiallyPaid", "Unpaid"],
            sales.Select(s => s.GetProperty("paymentStatus").GetString()).Distinct().Order());
        var expenses = await GetItemsAsync(ownerA, "/api/expenses?pageSize=100", ct);
        Assert.True(expenses.Select(e => e.GetProperty("category").GetString()).Distinct().Count() >= 3);
        Assert.Contains(expenses, e => e.GetProperty("seasonId").ValueKind == JsonValueKind.Null);

        // Tạo qua service thật nên thao tác nhạy cảm có nhật ký.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var actions = await db.AuditLogs.IgnoreQueryFilters().Select(a => a.Action).Distinct().ToListAsync(ct);
            Assert.Contains("Season.Close", actions);
            Assert.Contains("StockTransaction.StockOut", actions);
            Assert.Contains("Payment.Create", actions);
            Assert.Contains("Expense.Void", actions);
        }

        var ownerB = await LoginAsync(factory, "0900000020", ct);
        Assert.Empty(await GetItemsAsync(ownerB, "/api/seasons?pageSize=100", ct));
        Assert.Single(await GetItemsAsync(ownerB, "/api/plots?pageSize=100", ct));
    }

    private const string LoginPath = "/api/auth/login";

    private static async Task<HttpClient> LoginAsync(EmptyDatabaseFactory factory, string phone, CancellationToken ct)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(LoginPath, new { phone, password = DevDataSeeder.Password }, ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = (await login.ReadJsonAsync(ct)).GetProperty("data").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<List<JsonElement>> GetItemsAsync(HttpClient client, string path, CancellationToken ct)
    {
        var response = await client.GetAsync(path, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray().ToList();
    }

    private static async Task<RowCounts> CountRowsAsync(EmptyDatabaseFactory factory, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return new RowCounts(
            await db.Households.CountAsync(ct),
            await db.Users.CountAsync(ct),
            await db.Plots.IgnoreQueryFilters().CountAsync(ct),
            await db.Seasons.IgnoreQueryFilters().CountAsync(ct),
            await db.StockTransactions.IgnoreQueryFilters().CountAsync(ct),
            await db.Sales.IgnoreQueryFilters().CountAsync(ct));
    }

    private sealed record RowCounts(int Households, int Users, int Plots, int Seasons, int StockTransactions, int Sales);

    private static async Task<bool> SeedAsync(EmptyDatabaseFactory factory, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DevDataSeeder>().SeedAsync(ct);
    }

    // Database dùng chung của lượt test đã có nhiều hộ, nên mỗi test dữ liệu mẫu dùng một database mới trong cùng container.
    private sealed class EmptyDatabaseFactory(PostgresFixture postgres, string connectionString, string? adminPassword)
        : ApiFactory(postgres)
    {
        /// <param name="remoteHost">
        /// Nối tới container qua 127.0.0.2: vẫn là máy này nhưng không phải tên máy chủ seeder coi là máy mình,
        /// nên đóng vai database demo.
        /// </param>
        public static async Task<EmptyDatabaseFactory> CreateAsync(
            PostgresFixture postgres,
            CancellationToken ct,
            bool remoteHost = false,
            string? adminPassword = null)
        {
            var builder = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
            {
                Database = $"seed_{Guid.CreateVersion7():N}",
            };
            if (remoteHost)
            {
                builder.Host = "127.0.0.2";
            }

            var factory = new EmptyDatabaseFactory(postgres, builder.ConnectionString, adminPassword);
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync(ct);
            return factory;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connectionString,
                [DevDataSeeder.AdminPasswordKey] = adminPassword,
            }));
        }
    }
}
