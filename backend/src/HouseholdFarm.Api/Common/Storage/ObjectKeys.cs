using System.Text.RegularExpressions;

namespace HouseholdFarm.Api.Common.Storage;

/// <summary>
/// Sinh và kiểm tra khóa tệp. Khóa chỉ gồm GUID và đuôi theo định dạng thật của ảnh, không chứa tên tệp hay số điện thoại
/// người dùng gửi lên; phần đầu khóa cho biết mục đích và chủ của ảnh, để không dùng nhầm tệp của mục đích, của người khác.
/// </summary>
public static partial class ObjectKeys
{
    private const string AvatarRoot = "avatars";
    private const string HouseholdRoot = "households";

    /// <summary>Ảnh đại diện: <c>avatars/&lt;user_id&gt;/&lt;guid&gt;.&lt;đuôi&gt;</c>.</summary>
    public static string ForAvatar(Guid userId, ImageFormat format) =>
        $"{AvatarPrefix(userId)}{Guid.CreateVersion7():D}.{format.Extension()}";

    /// <summary>
    /// Ảnh minh chứng từ chối việc:
    /// <c>households/&lt;household_id&gt;/task-assignments/&lt;assignment_id&gt;/&lt;guid&gt;.&lt;đuôi&gt;</c>.
    /// </summary>
    public static string ForEvidence(Guid householdId, Guid assignmentId, ImageFormat format) =>
        $"{EvidencePrefix(householdId, assignmentId)}{Guid.CreateVersion7():D}.{format.Extension()}";

    public static bool IsAvatarOf(string objectKey, Guid userId) =>
        IsValid(objectKey) && objectKey.StartsWith(AvatarPrefix(userId), StringComparison.Ordinal);

    public static bool IsEvidenceOf(string objectKey, Guid householdId, Guid assignmentId) =>
        IsValid(objectKey) && objectKey.StartsWith(EvidencePrefix(householdId, assignmentId), StringComparison.Ordinal);

    /// <summary>
    /// Khóa đúng một trong hai mẫu trên. Kho trên máy từ chối khóa khác, nên không thể ghi, đọc ra ngoài thư mục kho.
    /// </summary>
    public static bool IsValid(string objectKey) => KeyPattern().IsMatch(objectKey);

    public static string ContentTypeOf(string objectKey) =>
        ImageFormats.FromExtension(Path.GetExtension(objectKey).TrimStart('.'))?.ContentType()
        ?? throw new ArgumentException("Khóa tệp không có đuôi ảnh hợp lệ.", nameof(objectKey));

    private static string AvatarPrefix(Guid userId) => $"{AvatarRoot}/{userId:D}/";

    private static string EvidencePrefix(Guid householdId, Guid assignmentId) =>
        $"{HouseholdRoot}/{householdId:D}/task-assignments/{assignmentId:D}/";

    [GeneratedRegex(
        @"^(avatars/[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}|households/[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}/task-assignments/[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12})/[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\.(jpg|png|webp)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
