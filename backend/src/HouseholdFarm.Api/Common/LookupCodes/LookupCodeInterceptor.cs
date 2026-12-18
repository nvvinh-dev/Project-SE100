using HouseholdFarm.Api.Common.Time;
using HouseholdFarm.Api.Domain.Common;
using HouseholdFarm.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace HouseholdFarm.Api.Common.LookupCodes;

/// <summary>
/// Cấp mã tra cứu (BR-GEN-15) cho mọi bản ghi mới có mã khi lưu, và giữ nguyên mã của bản ghi đã có.
/// </summary>
/// <remarks>
/// <para>
/// Phải đăng ký <b>sau</b> <c>CommonColumnsInterceptor</c>: phần ngày của mã lấy từ <c>CreatedAt</c> vừa điền, nên ngày tạo và
/// ngày trong mã luôn là cùng một thời điểm, kể cả lúc qua nửa đêm giờ Việt Nam; hộ lấy từ <c>HouseholdId</c> vừa điền.
/// </para>
/// <para>
/// Lần lưu không nằm trong giao dịch database thì interceptor tự mở một giao dịch bao cả bước lấy số lẫn bước ghi, commit khi lưu
/// xong, hủy khi lưu lỗi. Nếu service đã mở giao dịch, khóa dòng đếm được giữ đến khi giao dịch đó kết thúc.
/// BR-GEN-12: khi lưu nhiều lần, cần khóa đủ các dòng nghiệp vụ trước lần cấp mã đầu tiên.
/// Khóa thêm vật tư sau khi đã khóa dòng đếm có thể gây khóa chéo với giao dịch khác.
/// </para>
/// <para>Một instance gắn với một <c>AppDbContext</c> (đăng ký Scoped), vì giữ giao dịch tự mở giữa hai sự kiện lưu.</para>
/// </remarks>
public sealed class LookupCodeInterceptor(ILookupCodeGenerator generator, IAppClock clock) : SaveChangesInterceptor
{
    private IDbContextTransaction? _ownedTransaction;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context)
        {
            try
            {
                var pending = Prepare(context);
                if (pending.Count > 0)
                {
                    _ownedTransaction ??= context.Database.CurrentTransaction is null ? context.Database.BeginTransaction() : null;
                    foreach (var group in pending)
                    {
                        Assign(group, generator.Next(context, group.HouseholdId, group.Prefix, group.DateKey, group.Entries.Count));
                    }
                }
            }
            catch
            {
                RollbackOwnedTransaction();
                throw;
            }
        }

        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context)
        {
            try
            {
                var pending = Prepare(context);
                if (pending.Count > 0)
                {
                    if (_ownedTransaction is null && context.Database.CurrentTransaction is null)
                    {
                        _ownedTransaction = await context.Database.BeginTransactionAsync(cancellationToken);
                    }

                    foreach (var group in pending)
                    {
                        var codes = await generator.NextAsync(
                            context, group.HouseholdId, group.Prefix, group.DateKey, group.Entries.Count, cancellationToken);
                        Assign(group, codes);
                    }
                }
            }
            catch
            {
                await RollbackOwnedTransactionAsync();
                throw;
            }
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (_ownedTransaction is { } transaction)
        {
            _ownedTransaction = null;
            using (transaction)
            {
                transaction.Commit();
            }
        }

        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        if (_ownedTransaction is { } transaction)
        {
            _ownedTransaction = null;
            await using (transaction)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        RollbackOwnedTransaction();
        base.SaveChangesFailed(eventData);
    }

    public override async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        await RollbackOwnedTransactionAsync();
        await base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        RollbackOwnedTransaction();
        base.SaveChangesCanceled(eventData);
    }

    public override async Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        await RollbackOwnedTransactionAsync();
        await base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    // Nhóm bản ghi mới cần mã theo (hộ, tiền tố, ngày), xếp theo thứ tự cố định để hai giao dịch cùng lúc khóa các dòng đếm
    // theo cùng một thứ tự, không khóa chéo nhau. Trong một nhóm, mã cấp theo thứ tự bản ghi được thêm vào.
    private List<PendingGroup> Prepare(DbContext context)
    {
        var added = new List<(EntityEntry Entry, Guid HouseholdId, string Prefix, DateOnly DateKey)>();

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.Entity is not (ILookupCoded or ApplicationUser))
            {
                continue;
            }

            var code = entry.Property(nameof(ILookupCoded.Code));
            if (entry.State == EntityState.Modified)
            {
                // BR-GEN-15: mã không sửa được, kể cả khi Correct; trả lại giá trị cũ nếu bên nào lỡ gán.
                if (code.IsModified)
                {
                    code.CurrentValue = code.OriginalValue;
                    code.IsModified = false;
                }

                continue;
            }

            if (entry.State != EntityState.Added)
            {
                continue;
            }

            // Mã do hệ thống cấp, bỏ mọi giá trị bên tạo đã gán sẵn.
            code.CurrentValue = null;
            if (LookupCodePrefix.For(entry.Entity) is not { } prefix)
            {
                // Tài khoản Owner, SystemAdmin không có mã; bảng có cột code bắt buộc mà thiếu tiền tố là lỗi lập trình.
                if (entry.Entity is ILookupCoded)
                {
                    throw new InvalidOperationException(
                        $"Chưa khai báo tiền tố mã tra cứu cho {entry.Metadata.ClrType.Name} trong LookupCodePrefix.");
                }

                continue;
            }

            var householdId = entry.Property(nameof(IHouseholdOwned.HouseholdId)).CurrentValue as Guid?
                ?? throw new InvalidOperationException(
                    $"Bản ghi {entry.Metadata.ClrType.Name} mới có mã tra cứu nhưng không thuộc hộ nào.");
            var createdAt = (DateTime)entry.Property(nameof(IAuditable.CreatedAt)).CurrentValue!;
            if (createdAt == default)
            {
                throw new InvalidOperationException(
                    $"Bản ghi {entry.Metadata.ClrType.Name} mới chưa có CreatedAt: LookupCodeInterceptor phải chạy sau CommonColumnsInterceptor.");
            }

            added.Add((entry, householdId, prefix, clock.DateOf(createdAt)));
        }

        return added
            .GroupBy(a => (a.HouseholdId, a.Prefix, a.DateKey))
            .OrderBy(g => g.Key.HouseholdId)
            .ThenBy(g => g.Key.Prefix, StringComparer.Ordinal)
            .ThenBy(g => g.Key.DateKey)
            .Select(g => new PendingGroup(g.Key.HouseholdId, g.Key.Prefix, g.Key.DateKey, g.Select(a => a.Entry).ToList()))
            .ToList();
    }

    private static void Assign(PendingGroup group, IReadOnlyList<string> codes)
    {
        for (var i = 0; i < group.Entries.Count; i++)
        {
            group.Entries[i].Property(nameof(ILookupCoded.Code)).CurrentValue = codes[i];
        }
    }

    private void RollbackOwnedTransaction()
    {
        if (_ownedTransaction is { } transaction)
        {
            _ownedTransaction = null;
            using (transaction)
            {
                transaction.Rollback();
            }
        }
    }

    private async Task RollbackOwnedTransactionAsync()
    {
        if (_ownedTransaction is { } transaction)
        {
            _ownedTransaction = null;
            await using (transaction)
            {
                await transaction.RollbackAsync();
            }
        }
    }

    private sealed record PendingGroup(Guid HouseholdId, string Prefix, DateOnly DateKey, List<EntityEntry> Entries);
}
