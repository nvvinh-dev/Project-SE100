namespace HouseholdFarm.Api.Common.Storage;

public enum FileReferenceKind
{
    Avatar,
    Evidence,
}

/// <summary>
/// Nguồn khóa tệp đang được database tham chiếu. Mỗi module có cột khóa tệp đăng ký một nguồn,
/// để lệnh khôi phục chỉ đưa lại những tệp còn được dùng.
/// </summary>
public interface IFileReferenceSource
{
    FileReferenceKind Kind { get; }

    /// <summary>Liệt kê khóa đang dùng của mọi hộ cho lệnh khôi phục ngoài yêu cầu HTTP.</summary>
    IAsyncEnumerable<string> ListObjectKeysAsync(CancellationToken ct);
}

public enum FileBackupCommandKind
{
    Backup,
    Restore,
}

/// <summary>Lệnh <c>--backup-files &lt;thư mục&gt;</c> hoặc <c>--restore-files &lt;thư mục&gt;</c> (D-57).</summary>
public sealed record FileBackupCommand(FileBackupCommandKind Kind, string Directory)
{
    public const string BackupArgument = "--backup-files";
    public const string RestoreArgument = "--restore-files";

    /// <summary>Lệnh trong tham số dòng lệnh; không có thì <c>null</c>.</summary>
    public static FileBackupCommand? Parse(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var kind = args[i] switch
            {
                BackupArgument => FileBackupCommandKind.Backup,
                RestoreArgument => FileBackupCommandKind.Restore,
                _ => (FileBackupCommandKind?)null,
            };
            if (kind is null)
            {
                continue;
            }

            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException($"Thiếu thư mục sau {args[i]}.");
            }

            return new FileBackupCommand(kind.Value, args[i + 1]);
        }

        return null;
    }
}

/// <summary>
/// Sao lưu, khôi phục tệp của kho lưu tệp đang cấu hình ra một thư mục trên máy (D-57). Chạy cùng lúc với sao lưu database để
/// tệp và dữ liệu cùng một thời điểm. Khôi phục sau khi đã khôi phục database: chỉ đưa lại tệp có khóa trong database.
/// </summary>
public sealed class FileBackup(
    IFileStorage storage,
    IEnumerable<IFileReferenceSource> referenceSources,
    ILogger<FileBackup> logger)
{
    public Task RunAsync(FileBackupCommand command, CancellationToken ct) => command.Kind switch
    {
        FileBackupCommandKind.Backup => BackupAsync(command.Directory, ct),
        _ => RestoreAsync(command.Directory, ct),
    };

    /// <returns>Số tệp đã chép ra thư mục.</returns>
    public async Task<int> BackupAsync(string directory, CancellationToken ct)
    {
        var root = Path.GetFullPath(directory);
        var count = 0;
        await foreach (var objectKey in storage.ListAsync(ct))
        {
            if (!ObjectKeys.IsValid(objectKey))
            {
                continue;
            }

            var file = await storage.ReadAsync(objectKey, ct);
            if (file is null)
            {
                // Tệp bị xóa trong lúc đang sao lưu.
                continue;
            }

            var path = Path.Combine(root, objectKey.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, file.Content, ct);
            count++;
        }

        logger.LogInformation("Đã sao lưu {Count} tệp của kho lưu tệp", count);
        return count;
    }

    /// <returns>Số tệp đã đưa lại kho và số tệp bỏ qua (không có trong database, đã có trong kho, sai mẫu khóa).</returns>
    public async Task<(int Restored, int Skipped)> RestoreAsync(string directory, CancellationToken ct)
    {
        var root = Path.GetFullPath(directory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException("Không có thư mục sao lưu tệp.");
        }

        // D-57: thiếu nguồn khác với nguồn đã cấu hình nhưng chưa có ảnh.
        var sources = referenceSources.ToArray();
        foreach (var kind in Enum.GetValues<FileReferenceKind>())
        {
            if (!sources.Any(source => source.Kind == kind))
            {
                var name = kind == FileReferenceKind.Avatar ? "ảnh đại diện" : "ảnh minh chứng";
                throw new InvalidOperationException($"Thiếu nguồn tham chiếu {name}. Chưa khôi phục tệp nào.");
            }
        }

        var referenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            await foreach (var objectKey in source.ListObjectKeysAsync(ct))
            {
                referenced.Add(objectKey);
            }
        }

        var existing = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var objectKey in storage.ListAsync(ct))
        {
            existing.Add(objectKey);
        }

        int restored = 0, skipped = 0;
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var objectKey = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
            if (!ObjectKeys.IsValid(objectKey) || !referenced.Contains(objectKey) || existing.Contains(objectKey))
            {
                skipped++;
                continue;
            }

            await storage.SaveAsync(objectKey, await File.ReadAllBytesAsync(path, ct), ct);
            restored++;
        }

        logger.LogInformation("Đã khôi phục {Restored} tệp, bỏ qua {Skipped} tệp", restored, skipped);
        return (restored, skipped);
    }
}
