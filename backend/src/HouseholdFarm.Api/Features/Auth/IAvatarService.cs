using HouseholdFarm.Api.Common.Storage;

namespace HouseholdFarm.Api.Features.Auth;

/// <summary>Ảnh đại diện của người dùng (FR-AUTH-08, UC-AUTH-06). Không ghi nhật ký (BR-USR-18).</summary>
public interface IAvatarService
{
    /// <summary>
    /// Tải lên hoặc thay ảnh đại diện của chính mình, mọi vai trò kể cả Quản trị hệ thống; trả thông tin người đang đăng nhập
    /// với <c>avatarVersion</c> mới. Lỗi: <c>VALIDATION_ERROR</c>, <c>FILE_INVALID</c>, <c>FILE_STORAGE_UNAVAILABLE</c>.
    /// </summary>
    Task<CurrentUserResponse> UploadAsync(IFormFile? file, CancellationToken ct);

    /// <summary>Gỡ ảnh đại diện của chính mình; chưa có ảnh thì không làm gì.</summary>
    Task<CurrentUserResponse> RemoveAsync(CancellationToken ct);

    /// <summary>
    /// Ảnh đại diện của <paramref name="userId"/> nếu người đang đăng nhập được xem (BR-USR-18).
    /// Lỗi: <c>NOT_FOUND</c> khi không được xem hoặc người đó chưa có ảnh.
    /// </summary>
    Task<StoredFile> GetAsync(Guid userId, CancellationToken ct);
}
