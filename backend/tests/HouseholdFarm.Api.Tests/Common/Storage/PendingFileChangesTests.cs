using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.Extensions.Logging;

namespace HouseholdFarm.Api.Tests.Common.Storage;

public sealed class PendingFileChangesTests : IDisposable
{
    private readonly string _root = StorageTestFiles.NewTempDirectory();
    private readonly LocalFileStorage _storage;
    private readonly CapturingLogger<PendingFileChangesTests> _logger = new();

    public PendingFileChangesTests()
    {
        _storage = new LocalFileStorage(StorageTestFiles.Options(_root), new CapturingLogger<LocalFileStorage>());
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact(DisplayName = "BR-GEN-16: ghi database thất bại (không gọi Complete) thì tệp vừa lưu bị xóa, tệp cũ giữ nguyên")]
    public async Task NotCompleted_DeletesSavedFiles_KeepsOldFile()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.CreateVersion7();
        var oldKey = ObjectKeys.ForAvatar(userId, ImageFormat.Png);
        await _storage.SaveAsync(oldKey, StorageTestFiles.Png(), ct);
        string newKey;

        await using (var files = new PendingFileChanges(_storage, _logger))
        {
            newKey = await files.SaveAsync(
                ObjectKeys.ForAvatar(userId, ImageFormat.Jpeg),
                new UploadedImage(StorageTestFiles.Jpeg(), ImageFormat.Jpeg),
                ct);
            files.DeleteAfterComplete(oldKey);
            Assert.NotNull(await _storage.ReadAsync(newKey, ct));
            // Giả lập lỗi ghi database: thoát khối mà không gọi CompleteAsync.
        }

        Assert.Null(await _storage.ReadAsync(newKey, ct));
        Assert.NotNull(await _storage.ReadAsync(oldKey, ct));
    }

    [Fact(DisplayName = "BR-USR-18: database ghi xong thì giữ tệp mới, xóa tệp cũ; không có tệp cũ thì không xóa gì")]
    public async Task Completed_KeepsSavedFiles_DeletesOldFile()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.CreateVersion7();
        var oldKey = ObjectKeys.ForAvatar(userId, ImageFormat.Png);
        await _storage.SaveAsync(oldKey, StorageTestFiles.Png(), ct);
        string newKey;

        await using (var files = new PendingFileChanges(_storage, _logger))
        {
            newKey = await files.SaveAsync(
                ObjectKeys.ForAvatar(userId, ImageFormat.Jpeg),
                new UploadedImage(StorageTestFiles.Jpeg(), ImageFormat.Jpeg),
                ct);
            files.DeleteAfterComplete(oldKey);
            files.DeleteAfterComplete(null);
            await files.CompleteAsync(ct);
        }

        Assert.NotNull(await _storage.ReadAsync(newKey, ct));
        Assert.Null(await _storage.ReadAsync(oldKey, ct));
        Assert.Equal([newKey], await _storage.ListAsync(ct).ToListAsync(ct));
    }

    [Fact(DisplayName = "Database đã ghi xong mà kho lỗi khi xóa tệp cũ: thao tác vẫn thành công, ghi log cảnh báo không có khóa tệp")]
    public async Task Completed_DeleteOldFails_DoesNotThrow()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = Guid.CreateVersion7();
        var oldKey = ObjectKeys.ForAvatar(userId, ImageFormat.Png);
        var newKey = ObjectKeys.ForAvatar(userId, ImageFormat.Jpeg);
        await _storage.SaveAsync(oldKey, StorageTestFiles.Png(), ct);
        var storage = new FailingDeleteStorage(_storage);

        await using (var files = new PendingFileChanges(storage, _logger))
        {
            await files.SaveAsync(newKey, new UploadedImage(StorageTestFiles.Jpeg(), ImageFormat.Jpeg), ct);
            files.DeleteAfterComplete(oldKey);
            await files.CompleteAsync(ct);
        }

        Assert.Equal([oldKey, oldKey, oldKey], storage.Attempts);
        Assert.NotNull(await _storage.ReadAsync(newKey, ct));
        var log = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, log.Level);
        Assert.Null(log.Exception);
        Assert.DoesNotContain(oldKey, log.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(userId.ToString(), log.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "BR-GEN-16: kho lỗi khi lưu tệp mới thì lỗi FILE_STORAGE_UNAVAILABLE, không có tệp nào được lưu")]
    public async Task SaveFails_NothingIsKept()
    {
        var ct = TestContext.Current.CancellationToken;
        var storage = new FailingSaveStorage(_storage);

        await using (var files = new PendingFileChanges(storage, _logger))
        {
            var error = await Assert.ThrowsAsync<AppException>(() => files.SaveAsync(
                ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Jpeg),
                new UploadedImage(StorageTestFiles.Jpeg(), ImageFormat.Jpeg),
                ct));
            Assert.Equal(ErrorCodes.FileStorageUnavailable, error.Code);
        }

        Assert.Empty(await _storage.ListAsync(ct).ToListAsync(ct));
    }

    private sealed class FailingDeleteStorage(IFileStorage inner) : IFileStorage
    {
        public List<string> Attempts { get; } = [];

        public Task SaveAsync(string objectKey, ReadOnlyMemory<byte> content, CancellationToken ct) =>
            inner.SaveAsync(objectKey, content, ct);

        public Task<StoredFile?> ReadAsync(string objectKey, CancellationToken ct) => inner.ReadAsync(objectKey, ct);

        public Task DeleteAsync(string objectKey, CancellationToken ct)
        {
            Attempts.Add(objectKey);
            throw new AppException(ErrorCodes.FileStorageUnavailable, $"Không xóa được {objectKey}.");
        }

        public IAsyncEnumerable<string> ListAsync(CancellationToken ct) => inner.ListAsync(ct);
    }

    private sealed class FailingSaveStorage(IFileStorage inner) : IFileStorage
    {
        public Task SaveAsync(string objectKey, ReadOnlyMemory<byte> content, CancellationToken ct) =>
            throw new AppException(ErrorCodes.FileStorageUnavailable, "Kho lỗi.");

        public Task<StoredFile?> ReadAsync(string objectKey, CancellationToken ct) => inner.ReadAsync(objectKey, ct);

        public Task DeleteAsync(string objectKey, CancellationToken ct) => inner.DeleteAsync(objectKey, ct);

        public IAsyncEnumerable<string> ListAsync(CancellationToken ct) => inner.ListAsync(ct);
    }
}
