using HouseholdFarm.Api.Common.Errors;

namespace HouseholdFarm.Api.Common.Storage;

/// <summary>
/// Kho lưu tệp ảnh riêng tư (D-57): chỉ backend đọc, ghi; trình duyệt chỉ nhận ảnh qua endpoint đã kiểm tra quyền.
/// Khóa tệp luôn do <see cref="ObjectKeys"/> sinh, không nhận đường dẫn từ client.
/// </summary>
/// <remarks>
/// Kho lỗi hoặc không phản hồi thì ném <see cref="AppException"/> mã <c>FILE_STORAGE_UNAVAILABLE</c> (BR-GEN-16).
/// </remarks>
public interface IFileStorage
{
    /// <summary>Lưu tệp; khóa đã có thì ghi đè (khóa chứa GUID mới nên chỉ gặp khi khôi phục bản sao lưu).</summary>
    Task SaveAsync(string objectKey, ReadOnlyMemory<byte> content, CancellationToken ct);

    /// <summary>Nội dung tệp, <c>null</c> khi không có tệp.</summary>
    Task<StoredFile?> ReadAsync(string objectKey, CancellationToken ct);

    /// <summary>Xóa tệp; tệp không còn thì coi như đã xóa.</summary>
    Task DeleteAsync(string objectKey, CancellationToken ct);

    /// <summary>Mọi khóa tệp đang có trong kho, dùng cho sao lưu và khôi phục.</summary>
    IAsyncEnumerable<string> ListAsync(CancellationToken ct);
}

/// <param name="ContentType">Suy từ đuôi của khóa tệp, mà đuôi lấy từ định dạng thật lúc tải lên; không tin kiểu kho trả về.</param>
public sealed record StoredFile(byte[] Content, string ContentType);

internal static class FileStorageErrors
{
    public static AppException Unavailable() => new(
        ErrorCodes.FileStorageUnavailable,
        "Kho lưu ảnh đang không phản hồi, vui lòng thử lại sau.");
}
