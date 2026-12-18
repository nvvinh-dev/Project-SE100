namespace HouseholdFarm.Api.Common.Storage;

/// <summary>
/// Cấu hình nhóm khóa <c>Storage</c> (D-57). <c>Storage:SupabaseServiceKey</c> là bí mật, khai báo bằng <c>dotnet user-secrets</c>
/// hoặc biến môi trường, không ghi vào file cấu hình.
/// </summary>
public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>Số ảnh minh chứng tối đa của một lần từ chối việc (BR-GEN-16).</summary>
    public const int MaxEvidencePhotos = 5;

    public StorageProvider Provider { get; init; } = StorageProvider.Local;

    /// <summary>
    /// Thư mục chứa tệp khi <see cref="StorageProvider.Local"/>, nằm ngoài repo. Để trống thì dùng thư mục dữ liệu ứng dụng
    /// của người dùng trên máy (<see cref="DefaultLocalRoot"/>), để chạy thử không phải khai báo thêm.
    /// </summary>
    public string? LocalRoot { get; init; }

    public string? SupabaseUrl { get; init; }

    public string Bucket { get; init; } = "household-farm-private";

    public string? SupabaseServiceKey { get; init; }

    public long AvatarMaxBytes { get; init; } = 2 * 1024 * 1024;

    public long EvidenceMaxBytes { get; init; } = 5 * 1024 * 1024;

    public static string DefaultLocalRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HouseholdFarm",
        "files");

    /// <summary>
    /// Giới hạn kích thước yêu cầu của máy chủ: vừa đủ một lần gửi nhiều ảnh minh chứng lớn nhất,
    /// cộng 1 MB cho các trường chữ và phần bao của multipart.
    /// </summary>
    public long MaxRequestBodyBytes => (MaxEvidencePhotos * EvidenceMaxBytes) + (1024 * 1024);
}

public enum StorageProvider
{
    Local,
    Supabase,
}
