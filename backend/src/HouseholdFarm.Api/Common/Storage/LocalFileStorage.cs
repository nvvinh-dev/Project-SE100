using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;

namespace HouseholdFarm.Api.Common.Storage;

/// <summary>Kho lưu tệp là một thư mục trên máy, dùng khi phát triển và khi test (D-57).</summary>
public sealed class LocalFileStorage(IOptions<StorageOptions> options, ILogger<LocalFileStorage> logger) : IFileStorage
{
    private readonly string _root = Path.GetFullPath(
        string.IsNullOrWhiteSpace(options.Value.LocalRoot) ? StorageOptions.DefaultLocalRoot : options.Value.LocalRoot);

    public async Task SaveAsync(string objectKey, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        var path = PathOf(objectKey);
        // Ghi ra tệp tạm rồi đổi tên, để người đọc cùng lúc không thấy tệp ghi dở.
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(temp, content.ToArray(), ct);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp);
            throw Unavailable("lưu", e);
        }
    }

    public async Task<StoredFile?> ReadAsync(string objectKey, CancellationToken ct)
    {
        var path = PathOf(objectKey);
        try
        {
            return File.Exists(path)
                ? new StoredFile(await File.ReadAllBytesAsync(path, ct), ObjectKeys.ContentTypeOf(objectKey))
                : null;
        }
        catch (FileNotFoundException)
        {
            // Tệp vừa bị xóa giữa lúc kiểm tra và lúc đọc.
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw Unavailable("đọc", e);
        }
    }

    public Task DeleteAsync(string objectKey, CancellationToken ct)
    {
        var path = PathOf(objectKey);
        try
        {
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
            // Không có thư mục thì cũng không có tệp: coi như đã xóa.
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw Unavailable("xóa", e);
        }

        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<string> ListAsync([EnumeratorCancellation] CancellationToken ct)
    {
        if (!Directory.Exists(_root))
        {
            yield break;
        }

        foreach (var path in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            var key = Path.GetRelativePath(_root, path).Replace(Path.DirectorySeparatorChar, '/');
            // Bỏ tệp tạm đang ghi dở và tệp không do kho sinh.
            if (ObjectKeys.IsValid(key))
            {
                yield return key;
            }
        }

        await Task.CompletedTask;
    }

    private string PathOf(string objectKey)
    {
        if (!ObjectKeys.IsValid(objectKey))
        {
            throw new ArgumentException("Khóa tệp không đúng mẫu.", nameof(objectKey));
        }

        return Path.Combine(_root, objectKey.Replace('/', Path.DirectorySeparatorChar));
    }

    private Common.Errors.AppException Unavailable(string operation, Exception e)
    {
        // Không ghi đường dẫn, thông điệp lỗi của hệ điều hành vì chứa đường dẫn thư mục và mã tài khoản.
        logger.LogWarning("Kho lưu tệp trên máy lỗi khi {Operation} tệp: {ErrorType}", operation, e.GetType().Name);
        return FileStorageErrors.Unavailable();
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Tệp tạm còn sót không ảnh hưởng gì: danh sách tệp của kho bỏ qua tệp không đúng mẫu khóa.
        }
    }
}
