using System.Runtime.CompilerServices;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Tests.Infrastructure;

namespace HouseholdFarm.Api.Tests.Common.Storage;

public sealed class FileBackupTests : IDisposable
{
    private readonly string _storageRoot = StorageTestFiles.NewTempDirectory();
    private readonly string _backupRoot = StorageTestFiles.NewTempDirectory();
    private readonly LocalFileStorage _storage;

    public FileBackupTests()
    {
        _storage = new LocalFileStorage(StorageTestFiles.Options(_storageRoot), new CapturingLogger<LocalFileStorage>());
    }

    public void Dispose()
    {
        foreach (var root in new[] { _storageRoot, _backupRoot })
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact(DisplayName = "D-57: sao lưu chép mọi tệp của kho ra thư mục, giữ nguyên khóa tệp làm đường dẫn")]
    public async Task Backup_CopiesEveryFile()
    {
        var ct = TestContext.Current.CancellationToken;
        var avatar = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Png);
        var evidence = ObjectKeys.ForEvidence(Guid.CreateVersion7(), Guid.CreateVersion7(), ImageFormat.Jpeg);
        await _storage.SaveAsync(avatar, StorageTestFiles.Png(), ct);
        await _storage.SaveAsync(evidence, StorageTestFiles.Jpeg(), ct);

        var count = await Backup([]).BackupAsync(_backupRoot, ct);

        Assert.Equal(2, count);
        Assert.Equal(StorageTestFiles.Png(), await File.ReadAllBytesAsync(BackupPath(avatar), ct));
        Assert.Equal(StorageTestFiles.Jpeg(), await File.ReadAllBytesAsync(BackupPath(evidence), ct));
    }

    [Fact(DisplayName = "D-57: khôi phục chỉ đưa lại tệp database còn tham chiếu, bỏ qua tệp đã có trong kho và tệp lạ")]
    public async Task Restore_OnlyReferencedMissingFiles()
    {
        var ct = TestContext.Current.CancellationToken;
        var referencedMissing = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Png);
        var referencedExisting = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Jpeg);
        var notReferenced = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.WebP);
        await WriteBackup(referencedMissing, StorageTestFiles.Png());
        await WriteBackup(referencedExisting, StorageTestFiles.Jpeg(32));
        await WriteBackup(notReferenced, StorageTestFiles.WebP());
        await File.WriteAllTextAsync(Path.Combine(_backupRoot, "ghi-chu.txt"), "tệp lạ", ct);
        await _storage.SaveAsync(referencedExisting, StorageTestFiles.Jpeg(), ct);

        var (restored, skipped) = await Backup([referencedMissing, referencedExisting]).RestoreAsync(_backupRoot, ct);

        Assert.Equal((1, 3), (restored, skipped));
        Assert.Equal(StorageTestFiles.Png(), (await _storage.ReadAsync(referencedMissing, ct))!.Content);
        // Tệp đã có trong kho giữ nguyên, không bị bản sao lưu ghi đè.
        Assert.Equal(StorageTestFiles.Jpeg(), (await _storage.ReadAsync(referencedExisting, ct))!.Content);
        Assert.Null(await _storage.ReadAsync(notReferenced, ct));
    }

    [Theory(DisplayName = "D-57: thiếu nguồn tham chiếu phải dừng trước khi khôi phục bất kỳ tệp nào")]
    [InlineData(null, "ảnh đại diện")]
    [InlineData(FileReferenceKind.Avatar, "ảnh minh chứng")]
    [InlineData(FileReferenceKind.Evidence, "ảnh đại diện")]
    public async Task Restore_MissingReferenceSource_StopsBeforeWriting(FileReferenceKind? configured, string missing)
    {
        var ct = TestContext.Current.CancellationToken;
        var key = configured == FileReferenceKind.Evidence
            ? ObjectKeys.ForEvidence(Guid.CreateVersion7(), Guid.CreateVersion7(), ImageFormat.Png)
            : ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Png);
        await WriteBackup(key, StorageTestFiles.Png());
        IFileReferenceSource[] sources = configured is { } kind ? [new FixedReferences(kind, [key])] : [];
        var backup = new FileBackup(_storage, sources, new CapturingLogger<FileBackup>());

        var command = FileBackupCommand.Parse(["--restore-files", _backupRoot])!;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => backup.RunAsync(command, ct));
        Assert.Contains(missing, error.Message);
        Assert.Null(await _storage.ReadAsync(key, ct));
    }

    [Fact(DisplayName = "D-57: đủ nguồn nhưng chưa có ảnh thì bỏ qua tệp hết tham chiếu")]
    public async Task Restore_NoReferences_SkipsOrphan()
    {
        var key = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Png);
        await WriteBackup(key, StorageTestFiles.Png());
        Assert.Equal((0, 1), await Backup([]).RestoreAsync(_backupRoot, TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "D-57: hai lệnh sao lưu và khôi phục giữ nguyên nội dung tệp trong kho tạm")]
    public async Task RunCommands_RestoresOriginalBytes()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Png);
        var content = StorageTestFiles.Png();
        await _storage.SaveAsync(key, content, ct);
        var backup = Backup([key]);

        await backup.RunAsync(FileBackupCommand.Parse(["--backup-files", _backupRoot])!, ct);
        Assert.Equal(content, await File.ReadAllBytesAsync(BackupPath(key), ct));
        await _storage.DeleteAsync(key, ct);
        Assert.Null(await _storage.ReadAsync(key, ct));
        await backup.RunAsync(FileBackupCommand.Parse(["--restore-files", _backupRoot])!, ct);
        Assert.Equal(content, (await _storage.ReadAsync(key, ct))!.Content);
    }

    [Fact(DisplayName = "Khôi phục từ thư mục không có thì báo lỗi, không đụng tới kho")]
    public async Task Restore_MissingDirectory_Throws()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            () => Backup([]).RestoreAsync(_backupRoot, TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "Tham số dòng lệnh --backup-files, --restore-files cần thư mục đi kèm")]
    public void ParseCommand()
    {
        Assert.Null(FileBackupCommand.Parse(["--seed"]));
        Assert.Equal(
            new FileBackupCommand(FileBackupCommandKind.Backup, "D:/sao-luu"),
            FileBackupCommand.Parse(["--backup-files", "D:/sao-luu"]));
        Assert.Equal(
            new FileBackupCommand(FileBackupCommandKind.Restore, "/tmp/anh"),
            FileBackupCommand.Parse(["--restore-files", "/tmp/anh"]));
        Assert.Throws<ArgumentException>(() => FileBackupCommand.Parse(["--backup-files"]));
        Assert.Throws<ArgumentException>(() => FileBackupCommand.Parse(["--restore-files", "--seed"]));
    }

    [Fact(DisplayName = "D-57: bỏ qua khóa sai mẫu trước khi đọc tệp, vẫn sao lưu khóa hợp lệ")]
    public async Task Backup_InvalidKeyFromStorage_SkipsBeforeRead()
    {
        var ct = TestContext.Current.CancellationToken;
        var avatar = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Png);
        await _storage.SaveAsync(avatar, StorageTestFiles.Png(), ct);
        var backup = new FileBackup(new StorageWithInvalidKey(_storage), [], new CapturingLogger<FileBackup>());

        Assert.Equal(1, await backup.BackupAsync(_backupRoot, ct));
        Assert.True(File.Exists(BackupPath(avatar)));
    }

    private sealed class StorageWithInvalidKey(IFileStorage inner) : IFileStorage
    {
        public async IAsyncEnumerable<string> ListAsync([EnumeratorCancellation] CancellationToken ct)
        {
            yield return "../anh.png";
            await foreach (var key in inner.ListAsync(ct))
            {
                yield return key;
            }
        }

        public Task<StoredFile?> ReadAsync(string objectKey, CancellationToken ct)
        {
            Assert.True(ObjectKeys.IsValid(objectKey));
            return inner.ReadAsync(objectKey, ct);
        }

        public Task SaveAsync(string objectKey, ReadOnlyMemory<byte> content, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string objectKey, CancellationToken ct) => throw new NotSupportedException();
    }

    private FileBackup Backup(string[] referencedKeys) =>
        new(_storage, [new FixedReferences(FileReferenceKind.Avatar, referencedKeys),
            new FixedReferences(FileReferenceKind.Evidence, [])], new CapturingLogger<FileBackup>());

    private string BackupPath(string objectKey) =>
        Path.Combine(_backupRoot, objectKey.Replace('/', Path.DirectorySeparatorChar));

    private async Task WriteBackup(string objectKey, byte[] content)
    {
        var path = BackupPath(objectKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, TestContext.Current.CancellationToken);
    }

    private sealed class FixedReferences(FileReferenceKind kind, string[] keys) : IFileReferenceSource
    {
        public FileReferenceKind Kind => kind;

        public async IAsyncEnumerable<string> ListObjectKeysAsync([EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var key in keys)
            {
                yield return key;
            }

            await Task.CompletedTask;
        }
    }
}
