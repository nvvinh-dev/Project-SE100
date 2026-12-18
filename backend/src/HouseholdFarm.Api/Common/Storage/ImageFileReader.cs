using HouseholdFarm.Api.Common.Errors;
using Microsoft.Extensions.Options;

namespace HouseholdFarm.Api.Common.Storage;

/// <summary>Ảnh đã đọc và kiểm tra xong, sẵn sàng lưu vào kho.</summary>
public sealed record UploadedImage(byte[] Content, ImageFormat Format);

/// <summary>
/// Đọc tệp ảnh gửi lên bằng multipart và kiểm tra theo BR-GEN-16: số ảnh, dung lượng, định dạng thật theo byte đầu.
/// Ảnh đại diện và ảnh minh chứng có giới hạn riêng nên mỗi mục đích một hàm; quyền nghiệp vụ do service gọi kiểm tra.
/// </summary>
public sealed class ImageFileReader(IOptions<StorageOptions> options)
{
    /// <summary>Tên trường multipart của ảnh đại diện.</summary>
    public const string AvatarField = "file";

    /// <summary>Tên trường multipart của ảnh minh chứng (lặp lại cho nhiều ảnh).</summary>
    public const string EvidenceField = "photos";

    public async Task<UploadedImage> ReadAvatarAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null)
        {
            throw AppException.Validation(new Dictionary<string, string[]> { [AvatarField] = ["Vui lòng chọn ảnh."] });
        }

        return await ReadAsync(file, AvatarField, options.Value.AvatarMaxBytes, "Ảnh đại diện", ct);
    }

    /// <summary>0 đến <see cref="StorageOptions.MaxEvidencePhotos"/> ảnh; không gửi ảnh nào thì trả danh sách rỗng.</summary>
    public async Task<IReadOnlyList<UploadedImage>> ReadEvidenceAsync(IReadOnlyList<IFormFile>? photos, CancellationToken ct)
    {
        if (photos is null || photos.Count == 0)
        {
            return [];
        }

        if (photos.Count > StorageOptions.MaxEvidencePhotos)
        {
            throw AppException.FileInvalid(
                EvidenceField,
                $"Chỉ gửi được tối đa {StorageOptions.MaxEvidencePhotos} ảnh minh chứng.");
        }

        var images = new List<UploadedImage>(photos.Count);
        foreach (var photo in photos)
        {
            images.Add(await ReadAsync(photo, EvidenceField, options.Value.EvidenceMaxBytes, "Mỗi ảnh minh chứng", ct));
        }

        return images;
    }

    private static async Task<UploadedImage> ReadAsync(
        IFormFile file,
        string field,
        long maxBytes,
        string label,
        CancellationToken ct)
    {
        if (file.Length > maxBytes)
        {
            throw AppException.FileInvalid(field, $"{label} tối đa {FormatMegabytes(maxBytes)}.");
        }

        var content = new byte[file.Length];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadExactlyAsync(content, ct);
        }

        var format = ImageFormats.Detect(content)
            ?? throw AppException.FileInvalid(field, "Chỉ nhận ảnh JPEG, PNG hoặc WebP.");

        return new UploadedImage(content, format);
    }

    private static string FormatMegabytes(long bytes) =>
        $"{(bytes / (1024d * 1024d)).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"))} MB";
}
