namespace HouseholdFarm.Api.Features.Auth;

public static class AvatarVersions
{
    /// <summary>
    /// <c>avatarVersion</c> trả cho giao diện: phần GUID của khóa tệp, đổi mỗi lần đổi ảnh vì khóa luôn chứa GUID mới;
    /// <c>null</c> khi chưa có ảnh. Không trả cả khóa tệp để không lộ đường dẫn của kho lưu tệp.
    /// </summary>
    public static string? Of(string? avatarObjectKey) =>
        avatarObjectKey is null ? null : Path.GetFileNameWithoutExtension(avatarObjectKey);
}
