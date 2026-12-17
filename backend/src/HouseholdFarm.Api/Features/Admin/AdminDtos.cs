using HouseholdFarm.Api.Common.Responses;
using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Features.Admin;

/// <summary>
/// Một tài khoản thuộc hộ, ở mức thông tin tài khoản (FR-ADM-01): không có dữ liệu sản xuất, tài chính.
/// Tài khoản Quản trị hệ thống không có trong danh sách (BR-USR-06).
/// </summary>
/// <param name="IsLocked">Khóa do Chủ hộ hoặc Quản trị thực hiện, khác khóa tạm do đăng nhập sai (BR-USR-15).</param>
public sealed record AdminAccountResponse(
    Guid Id,
    string? Code,
    string FullName,
    string Phone,
    UserRole Role,
    Guid HouseholdId,
    string HouseholdCode,
    string HouseholdName,
    bool IsLocked,
    DateTime CreatedAt);

/// <summary>
/// Tham số danh sách tài khoản: <c>search</c> tìm theo họ tên, số điện thoại, mã hộ, tên hộ; sắp xếp theo
/// <see cref="SortFields"/>, mặc định theo họ tên.
/// </summary>
public sealed record AdminAccountQuery : PageQuery
{
    /// <summary>Các trường sắp xếp được, tên camelCase như trong phản hồi.</summary>
    public static readonly IReadOnlyList<string> SortFields = ["fullName", "householdCode", "createdAt"];

    public UserRole? Role { get; init; }

    public bool? IsLocked { get; init; }
}

/// <summary>Quản trị đặt mật khẩu mới cho Chủ hộ quên mật khẩu (thao tác <c>ResetPassword</c>, FR-ADM-03).</summary>
public sealed record ResetAccountPasswordRequest(string NewPassword);

/// <summary>Quản trị truy cập hỗ trợ một hộ (thao tác <c>SupportAccess</c>, FR-ADM-04): lý do bắt buộc (BR-GEN-06).</summary>
public sealed record SupportAccessRequest(string Reason);

/// <summary>
/// Bản tóm tắt chỉ đọc của một hộ cho truy cập hỗ trợ (BR-USR-16). Cố ý không có giá, chi phí, doanh thu, công nợ, giá trị kho.
/// </summary>
public sealed record HouseholdSupportSummaryResponse(
    SupportHouseholdItem Household,
    IReadOnlyList<SupportMemberItem> Members,
    IReadOnlyList<SupportPlotItem> Plots,
    IReadOnlyList<SupportCropItem> Crops,
    IReadOnlyList<SupportSeasonItem> Seasons,
    IReadOnlyList<SupportFarmTaskCountItem> FarmTaskCounts);

public sealed record SupportHouseholdItem(
    Guid Id,
    string Code,
    string Name,
    string ProductionAddress,
    string? ContactInfo,
    DateTime CreatedAt);

/// <summary>Thành viên của hộ: chỉ họ tên, vai trò, trạng thái tài khoản (BR-USR-16), không có số điện thoại.</summary>
public sealed record SupportMemberItem(Guid Id, string FullName, UserRole Role, bool IsLocked);

public sealed record SupportPlotItem(
    Guid Id,
    string Code,
    decimal AreaM2,
    string? LocationDescription,
    SoilType SoilType,
    WaterSource WaterSource,
    RecordStatus Status);

public sealed record SupportCropItem(Guid Id, string Code, string Name, CropGroup Group, Unit YieldUnit, RecordStatus Status);

public sealed record SupportSeasonItem(
    Guid Id,
    string Code,
    string PlotCode,
    string? PlotLocationDescription,
    string CropName,
    DateOnly StartDate,
    DateOnly ExpectedHarvestDate,
    SeasonStatus Status);

/// <summary>Số công việc của cả hộ theo một trạng thái; trạng thái chưa có công việc nào vẫn có dòng với số 0.</summary>
public sealed record SupportFarmTaskCountItem(FarmTaskStatus Status, int Count);
