using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Tests.Infrastructure;

namespace HouseholdFarm.Api.Tests.Common.Storage;

public sealed class LocalFileStorageTests : IDisposable
{
    private readonly string _root = StorageTestFiles.NewTempDirectory();
    private readonly CapturingLogger<LocalFileStorage> _logger = new();
    private readonly LocalFileStorage _storage;

    public LocalFileStorageTests()
    {
        _storage = new LocalFileStorage(StorageTestFiles.Options(_root), _logger);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact(DisplayName = "Kho trên máy: lưu, đọc, liệt kê, xóa một tệp trong thư mục tạm")]
    public async Task SaveReadListDelete_RoundTrip()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Png);
        var content = StorageTestFiles.Png(100);

        await _storage.SaveAsync(key, content, ct);

        var file = await _storage.ReadAsync(key, ct);
        Assert.NotNull(file);
        Assert.Equal(content, file.Content);
        Assert.Equal("image/png", file.ContentType);
        Assert.Equal([key], await _storage.ListAsync(ct).ToListAsync(ct));
        Assert.True(File.Exists(Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar))));

        await _storage.DeleteAsync(key, ct);

        Assert.Null(await _storage.ReadAsync(key, ct));
        Assert.Empty(await _storage.ListAsync(ct).ToListAsync(ct));
    }

    [Fact(DisplayName = "Kho trên máy: đọc tệp không có trả null, xóa tệp không có không báo lỗi, kho chưa có thư mục liệt kê rỗng")]
    public async Task MissingFile_IsNotAnError()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Jpeg);

        Assert.Null(await _storage.ReadAsync(key, ct));
        await _storage.DeleteAsync(key, ct);
        Assert.Empty(await _storage.ListAsync(ct).ToListAsync(ct));
    }

    [Fact(DisplayName = "Kho trên máy: không ghi, đọc theo khóa sai mẫu, kể cả đường dẫn lùi ra ngoài thư mục kho")]
    public async Task InvalidKey_IsRefused()
    {
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<ArgumentException>(() => _storage.SaveAsync("avatars/../../ngoai-kho.jpg", StorageTestFiles.Jpeg(), ct));
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.ReadAsync("../appsettings.json", ct));
        Assert.False(Directory.Exists(_root));
    }

    [Fact(DisplayName = "Kho trên máy lỗi ghi thì FILE_STORAGE_UNAVAILABLE, log không chứa đường dẫn tệp")]
    public async Task IoError_IsStorageUnavailable()
    {
        var ct = TestContext.Current.CancellationToken;
        // Thư mục kho là một tệp: không tạo được thư mục con.
        Directory.CreateDirectory(Path.GetDirectoryName(_root)!);
        await File.WriteAllTextAsync(_root, "không phải thư mục", ct);
        try
        {
            var key = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Jpeg);

            var error = await Assert.ThrowsAsync<AppException>(() => _storage.SaveAsync(key, StorageTestFiles.Jpeg(), ct));

            Assert.Equal(ErrorCodes.FileStorageUnavailable, error.Code);
            var log = Assert.Single(_logger.Entries);
            Assert.DoesNotContain(_root, log.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(key, log.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(_root);
        }
    }
}
