using HouseholdFarm.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace HouseholdFarm.Api.Data;

internal static class NotificationDeduplication
{
    public static async Task ExcludeDuplicatesAsync(
        AppDbContext db, EntityEntry<Notification>[] pending, CancellationToken ct)
    {
        // BR-NTF-04: hai giao dịch có thể cùng thấy chưa có tin ở bước chọn người nhận.
        // Khóa theo thứ tự cố định, kể cả khi hai bên thêm nhiều tin theo thứ tự khác nhau.
        var keys = pending.Select(e => $"notification:{e.Entity.RecipientId}:{e.Entity.DedupKey}").ToArray();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT pg_advisory_xact_lock(lock_id)
            FROM (
                SELECT DISTINCT hashtextextended(k, 0) AS lock_id
                FROM unnest({keys}::text[]) AS t(k)
                ORDER BY lock_id
            ) AS locks
            """, ct);

        // Đọc ở câu lệnh riêng sau khi giữ khóa để thấy lần lưu vừa hoàn tất của bên kia.
        var recipients = pending.Select(e => e.Entity.RecipientId).Distinct().ToArray();
        var dedupKeys = pending.Select(e => e.Entity.DedupKey!).Distinct().ToArray();
        var existing = await db.Notifications
            .Where(n => recipients.Contains(n.RecipientId) && n.DedupKey != null && dedupKeys.Contains(n.DedupKey))
            .Select(n => new { n.RecipientId, n.DedupKey })
            .ToListAsync(ct);
        var seen = existing.Select(n => (n.RecipientId, n.DedupKey)).ToHashSet();
        foreach (var entry in pending)
        {
            if (!seen.Add((entry.Entity.RecipientId, entry.Entity.DedupKey)))
            {
                entry.State = EntityState.Detached;
            }
        }
    }
}
