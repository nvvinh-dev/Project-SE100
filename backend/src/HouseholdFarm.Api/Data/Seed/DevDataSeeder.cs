using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Time;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Crops;
using HouseholdFarm.Api.Features.Plots;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HouseholdFarm.Api.Data.Seed;

/// <summary>
/// Dữ liệu mẫu để chạy thử và demo, chạy bằng <c>dotnet run -- --seed</c>: tài khoản Quản trị hệ thống (BR-USR-06),
/// hai hộ A và B, mỗi hộ có Chủ hộ, hai Thành viên hộ (một người đủ ba quyền bổ sung, một người không có), một Nhân công.
/// Hộ A có đủ dữ liệu nghiệp vụ cho demo (xem <see cref="SeedHouseholdAAsync"/>); hộ B chỉ có một thửa, một cây để thử tách dữ liệu theo hộ.
/// </summary>
/// <remarks>
/// Chỉ chạy khi database chưa có hộ nào, để chạy lại không nhân đôi dữ liệu. Tên, số điện thoại đều là giả vì dữ liệu mẫu
/// cũng là dữ liệu gửi cho Gemini (D-18).
/// <para>
/// Tài khoản và hộ ghi thẳng trong một giao dịch. Dữ liệu nghiệp vụ tạo qua service thật, đăng nhập giả lập bằng tài khoản mẫu,
/// để giá vốn, tồn, nhật ký, trạng thái tính đúng như khi dùng ứng dụng. Các service tự mở giao dịch riêng nên phần này không
/// gói được trong một giao dịch: lỗi giữa chừng thì xóa database rồi chạy lại.
/// </para>
/// </remarks>
public sealed partial class DevDataSeeder(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    CurrentUser currentUser,
    IAppClock clock,
    IServiceProvider services,
    IConfiguration configuration,
    ILogger<DevDataSeeder> logger)
{
    /// <summary>Mật khẩu của mọi tài khoản mẫu, chỉ dùng cho dữ liệu mẫu.</summary>
    public const string Password = "MatKhauMau@2026";

    /// <summary>Khóa bí mật chứa mật khẩu Quản trị hệ thống khi database không ở máy mình.</summary>
    public const string AdminPasswordKey = "Seed:AdminPassword";

    // So đúng tên máy chủ trong chuỗi kết nối, không phân giải tên: database nào không ghi rõ là máy mình thì coi là database demo.
    private static readonly string[] _localHosts = ["localhost", "127.0.0.1", "::1"];

    /// <summary>
    /// Tạo dữ liệu mẫu; trả <c>false</c> khi database đã có hộ nên không tạo gì. Database không ở máy mình mà chưa khai báo
    /// <see cref="AdminPasswordKey"/> thì ném lỗi, không tạo gì.
    /// </summary>
    public async Task<bool> SeedAsync(CancellationToken ct)
    {
        if (await db.Households.AnyAsync(ct))
        {
            logger.LogInformation("Database đã có hộ, bỏ qua dữ liệu mẫu");
            return false;
        }

        var adminPassword = ResolveAdminPassword();

        HouseholdUsers usersA;
        HouseholdUsers usersB;

        // Tài khoản và hộ trong một giao dịch: lỗi ở bước này thì không để lại hộ thiếu tài khoản, lần chạy sau vẫn tạo được.
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await CreateUserAsync(householdId: null, UserRole.SystemAdmin, "Quản trị hệ thống", "0900000001", adminPassword);

            var householdA = new Household
            {
                Code = "HH000001",
                Name = "Hộ mẫu A",
                ProductionAddress = "Ấp Mẫu 1, xã Mẫu Thuận",
            };
            var householdB = new Household
            {
                Code = "HH000002",
                Name = "Hộ mẫu B",
                ProductionAddress = "Ấp Mẫu 2, xã Mẫu Thuận",
            };
            db.Households.AddRange(householdA, householdB);
            await db.SaveChangesAsync(ct);

            usersA = await CreateHouseholdUsersAsync(householdA, "A", phonePrefix: "090000001");
            usersB = await CreateHouseholdUsersAsync(householdB, "B", phonePrefix: "090000002");

            await transaction.CommitAsync(ct);
        }

        await SeedHouseholdAAsync(usersA, ct);
        await SeedHouseholdBAsync(usersB, ct);

        logger.LogInformation("Đã tạo dữ liệu mẫu: 1 tài khoản quản trị, 2 hộ, 8 tài khoản trong hộ, dữ liệu nghiệp vụ của hộ A");
        return true;

        // Số điện thoại của hộ: <phonePrefix>0 là Chủ hộ, 1 và 2 là Thành viên hộ, 3 là Nhân công.
        async Task<HouseholdUsers> CreateHouseholdUsersAsync(Household household, string label, string phonePrefix)
        {
            var owner = await CreateUserAsync(household.Id, UserRole.Owner, $"Chủ hộ {label}", phonePrefix + "0");
            var fullMember = await CreateUserAsync(
                household.Id, UserRole.Member, $"Thành viên đủ quyền {label}", phonePrefix + "1",
                canManageStock: true, canManageFinance: true, canCloseSeason: true);
            var member = await CreateUserAsync(household.Id, UserRole.Member, $"Thành viên {label}", phonePrefix + "2");
            var worker = await CreateUserAsync(household.Id, UserRole.Worker, $"Nhân công {label}", phonePrefix + "3");
            return new HouseholdUsers(owner, fullMember, member, worker);
        }
    }

    // Hộ B chỉ cần vài dòng để thử tách dữ liệu theo hộ.
    private async Task SeedHouseholdBAsync(HouseholdUsers users, CancellationToken ct)
    {
        await SignInAsync(users.Owner, ct);

        await CallAsync(
            new CreatePlotRequest("TD001", 1200m, "Ruộng đầu xóm", SoilType.Sandy, null, WaterSource.Rainwater, null, null),
            Service<IPlotService>().CreateAsync, ct);
        await CallAsync(
            new CreateCropRequest("Ngô nếp", CropGroup.Staple, null, Unit.Kilogram, null),
            Service<ICropService>().CreateAsync, ct);
    }

    // Repo công khai mật khẩu mẫu: trên database demo, ai đọc repo cũng vào được Quản trị hệ thống, và ứng dụng không cho
    // đặt lại mật khẩu tài khoản này (BR-USR-06). Nên ngoài máy mình thì bắt buộc mật khẩu riêng từ user-secrets.
    private string ResolveAdminPassword()
    {
        var host = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()).Host ?? string.Empty;
        var isLocal = host.Split(',').All(h => _localHosts.Contains(h.Trim(), StringComparer.OrdinalIgnoreCase));
        if (isLocal)
        {
            return Password;
        }

        var configured = configuration[AdminPasswordKey];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        throw new InvalidOperationException(
            $"Database không ở máy này nên tài khoản Quản trị hệ thống không được dùng mật khẩu mẫu. "
            + $"Khai báo mật khẩu riêng bằng: dotnet user-secrets set \"{AdminPasswordKey}\" \"<mật khẩu>\"");
    }

    // Tạo qua UserManager để mật khẩu được băm và tài khoản bật khóa tạm như tài khoản đăng ký thật (BR-USR-15).
    private async Task<ApplicationUser> CreateUserAsync(
        Guid? householdId,
        UserRole role,
        string fullName,
        string phone,
        string password = Password,
        bool canManageStock = false,
        bool canManageFinance = false,
        bool canCloseSeason = false)
    {
        var user = new ApplicationUser
        {
            HouseholdId = householdId,
            FullName = fullName,
            Role = role,
            UserName = phone,
            PhoneNumber = phone,
            CanManageStock = canManageStock,
            CanManageFinance = canManageFinance,
            CanCloseSeason = canCloseSeason,
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Không tạo được tài khoản mẫu: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }

        return user;
    }

    // Đóng vai người đăng nhập giống CurrentUserMiddleware, để service kiểm tra quyền và điền hộ, người tạo như yêu cầu thật.
    private async Task SignInAsync(ApplicationUser user, CancellationToken ct)
    {
        currentUser.SignIn(
            user.Id, user.HouseholdId, user.Role, user.CanManageStock, user.CanManageFinance, user.CanCloseSeason);
        currentUser.SetAssignedSeasonIds(await db.SeasonAssignments
            .AsNoTracking()
            .Where(a => a.UserId == user.Id)
            .Select(a => a.SeasonId)
            .ToListAsync(ct));
    }

    private T Service<T>()
        where T : notnull => services.GetRequiredService<T>();

    // Chạy validator của request trước khi gọi service, như ValidationFilter làm với yêu cầu thật: dữ liệu mẫu sai định dạng thì
    // dừng ngay thay vì lưu thứ API không bao giờ nhận.
    private async Task<TResponse> CallAsync<TRequest, TResponse>(
        TRequest request,
        Func<TRequest, CancellationToken, Task<TResponse>> action,
        CancellationToken ct)
    {
        if (services.GetService<FluentValidation.IValidator<TRequest>>() is { } validator)
        {
            var result = await validator.ValidateAsync(request, ct);
            if (!result.IsValid)
            {
                throw new InvalidOperationException(
                    $"Dữ liệu mẫu {typeof(TRequest).Name} không hợp lệ: "
                    + string.Join("; ", result.Errors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}")));
            }
        }

        return await action(request, ct);
    }

    private sealed record HouseholdUsers(
        ApplicationUser Owner,
        ApplicationUser FullMember,
        ApplicationUser Member,
        ApplicationUser Worker);
}
