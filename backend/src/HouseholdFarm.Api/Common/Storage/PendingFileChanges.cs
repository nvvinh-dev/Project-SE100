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
/// await files.CompleteAsync(CancellationToken.None);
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

    /// <summary>Đã commit thì giữ tệp mới và dọn tệp cũ kể cả khi người dùng ngắt yêu cầu.</summary>
    /// <param name="ct">Không truyền token của yêu cầu vì giao dịch đã hoàn tất.</param>
    public async Task CompleteAsync(CancellationToken ct)
    {
        _completed = true;
        foreach (var objectKey in _deleteAfterComplete)
        {
            await DeleteOldFileAsync(objectKey, ct);
        }
    }

    private async Task DeleteOldFileAsync(string objectKey, CancellationToken ct)
    {
        const int maxAttempts = 3;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            // BR-USR-18: kho có thể lỗi tạm thời, nhưng không để việc dọn ảnh giữ phản hồi quá lâu.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            if (await TryDeleteAsync(objectKey, timeout.Token))
            {
                return;
            }

            if (attempt == maxAttempts || ct.IsCancellationRequested)
            {
                logger.LogWarning("Không xóa được tệp cũ sau {Attempts} lần thử, tệp có thể còn trong kho", attempt);
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt), CancellationToken.None);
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
            if (!await TryDeleteAsync(objectKey, CancellationToken.None))
            {
                logger.LogWarning("Không xóa được tệp vừa lưu khỏi kho lưu tệp, tệp còn lại trong kho");
            }
        }
    }

    private async Task<bool> TryDeleteAsync(string objectKey, CancellationToken ct)
    {
        try
        {
            await storage.DeleteAsync(objectKey, ct);
            return true;
        }
        catch (Exception e) when (e is Errors.AppException or OperationCanceledException)
        {
            return false;
        }
    }
}
