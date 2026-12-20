using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Households;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.Auth;

public sealed class AvatarService(
    AppDbContext db,
    IFileStorage storage,
    ImageFileReader imageReader,
    RefreshTokenRevoker refreshTokenRevoker,
    IAuthService authService,
    ICurrentUser currentUser,
    ILogger<AvatarService> logger) : IAvatarService
{
    public async Task<CurrentUserResponse> UploadAsync(IFormFile? file, CancellationToken ct)
    {
        currentUser.EnsureAuthenticated();
        var userId = currentUser.UserId;

        // BR-USR-18: chỉ chính chủ đổi được ảnh, nên không nhận userId từ client.
        var image = await imageReader.ReadAvatarAsync(file, ct);

        // BR-GEN-16: lưu tệp vào kho trước khi ghi database; ghi database lỗi thì PendingFileChanges xóa tệp vừa lưu.
        await using var files = new PendingFileChanges(storage, logger);
        var newKey = await files.SaveAsync(ObjectKeys.ForAvatar(userId, image.Format), image, ct);

        var oldKey = await ReplaceAvatarKeyAsync(userId, newKey, ct);

        // BR-USR-18: tệp cũ chỉ xóa sau khi database đã trỏ sang tệp mới.
        files.DeleteAfterComplete(oldKey);
        await files.CompleteAsync(CancellationToken.None);

        return await authService.GetMeAsync(ct);
    }

    public async Task<CurrentUserResponse> RemoveAsync(CancellationToken ct)
    {
        currentUser.EnsureAuthenticated();

        await using var files = new PendingFileChanges(storage, logger);
        var oldKey = await ReplaceAvatarKeyAsync(currentUser.UserId, newKey: null, ct);
        files.DeleteAfterComplete(oldKey);
        await files.CompleteAsync(CancellationToken.None);

        return await authService.GetMeAsync(ct);
    }

    public async Task<StoredFile> GetAsync(Guid userId, CancellationToken ct)
    {
        currentUser.EnsureAuthenticated();

        var objectKey = await VisibleUsers(userId)
            .Select(u => u.AvatarObjectKey)
            .SingleOrDefaultAsync(ct)
            ?? throw AppException.NotFound("ảnh đại diện");

        // Khóa trong database luôn do backend sinh; vẫn kiểm tra để không đọc nhầm tệp của mục đích khác, người khác.
        if (!ObjectKeys.IsAvatarOf(objectKey, userId))
        {
            throw AppException.NotFound("ảnh đại diện");
        }

        return await storage.ReadAsync(objectKey, ct) ?? throw AppException.NotFound("ảnh đại diện");
    }

    /// <summary>Ghi khóa tệp mới (hoặc để trống), trả khóa tệp cũ để xóa sau khi giao dịch database đã commit.</summary>
    private async Task<string?> ReplaceAvatarKeyAsync(Guid userId, string? newKey, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Khóa dòng người dùng trước khi đọc khóa cũ: hai lần đổi ảnh cùng lúc chạy lần lượt, lần sau xóa đúng tệp của lần trước.
        await refreshTokenRevoker.LockUserAsync(userId, ct);
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);

        var oldKey = user.AvatarObjectKey;
        if (oldKey == newKey)
        {
            return null;
        }

        user.AvatarObjectKey = newKey;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        // BR-USR-18: không xóa nhầm tệp của tài khoản khác nếu khóa cũ bị sai.
        return oldKey is not null && ObjectKeys.IsAvatarOf(oldKey, userId) ? oldKey : null;
    }

    /// <summary>
    /// BR-USR-18: chính chủ; người xem được người đó trong danh sách người trong hộ; Quản trị hệ thống với tài khoản thuộc hộ
    /// (danh sách quản trị, FR-ADM-01). Người khác được xử lý như không tồn tại (BR-GEN-02).
    /// </summary>
    private IQueryable<Domain.Entities.ApplicationUser> VisibleUsers(Guid userId)
    {
        var users = db.Users.AsNoTracking().Where(u => u.Id == userId);

        if (userId == currentUser.UserId)
        {
            return users;
        }

        if (currentUser.Role == UserRole.SystemAdmin)
        {
            return users.Where(u => u.Role != UserRole.SystemAdmin && u.HouseholdId != null);
        }

        return users.VisibleInMemberList(db, currentUser);
    }
}
