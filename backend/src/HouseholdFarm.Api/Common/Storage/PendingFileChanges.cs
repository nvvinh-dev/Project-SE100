namespace HouseholdFarm.Api.Common.Storage;

/// <summary>
/// Giữ đúng thứ tự lưu tệp và ghi database của BR-GEN-16, BR-USR-18:
/// tệp mới lưu vào kho trước khi ghi database; ghi database thất bại thì xóa tệp vừa lưu;
/// tệp cũ chỉ xóa sau khi database đã ghi xong, nên không bao giờ xóa tệp còn được tham chiếu.
/// </summary>
/// <example>
/// <code>
/// await using var files = new PendingFileChanges(_storage, _logger);
/// var key = await files.SaveAsync(ObjectKeys.ForAvatar(userId, image.Format), image, ct);
/// // Khóa dòng, đọc khóa tệp cũ, ghi khóa mới, commit giao dịch database.
/// files.DeleteAfterComplete(oldKey);
/// await files.CompleteAsync(ct);
/// </code>
/// Hai yêu cầu thay cùng một ảnh: khóa dòng chủ ảnh trước khi đọc khóa cũ, để yêu cầu sau thấy và xóa đúng tệp của yêu cầu trước.
/// </example>
public sealed class PendingFileChanges(IFileStorage storage, ILogger logger) : IAsyncDisposable
{
    private readonly List<string> _saved = [];
    private readonly List<string> _deleteAfterComplete = [];
    private bool _completed;

    public async Task<string> SaveAsync(string objectKey, UploadedImage image, CancellationToken ct)
    {
        await storage.SaveAsync(objectKey, image.Content, ct);
        _saved.Add(objectKey);
        return objectKey;
    }

    /// <summary>Tệp không còn được tham chiếu sau khi database ghi xong (ảnh cũ bị thay, bị gỡ).</summary>
    public void DeleteAfterComplete(string? objectKey)
    {
        if (objectKey is not null)
        {
            _deleteAfterComplete.Add(objectKey);
        }
    }

    /// <summary>Gọi sau khi database đã commit: giữ các tệp vừa lưu, xóa các tệp cũ.</summary>
    public async Task CompleteAsync(CancellationToken ct)
    {
        _completed = true;
        foreach (var objectKey in _deleteAfterComplete)
        {
            // Database đã ghi xong nên thao tác của người dùng đã thành công; xóa tệp cũ lỗi chỉ để lại tệp thừa trong kho.
            await TryDeleteAsync(objectKey, "cũ", ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_completed)
        {
            return;
        }

        foreach (var objectKey in _saved)
        {
            // Không dùng token của yêu cầu: người dùng hủy yêu cầu thì vẫn phải dọn tệp vừa lưu.
            await TryDeleteAsync(objectKey, "vừa lưu", CancellationToken.None);
        }
    }

    private async Task TryDeleteAsync(string objectKey, string kind, CancellationToken ct)
    {
        try
        {
            await storage.DeleteAsync(objectKey, ct);
        }
        catch (Exception e) when (e is Errors.AppException or OperationCanceledException)
        {
            logger.LogWarning("Không xóa được tệp {Kind} khỏi kho lưu tệp, tệp còn lại trong kho", kind);
        }
    }
}
