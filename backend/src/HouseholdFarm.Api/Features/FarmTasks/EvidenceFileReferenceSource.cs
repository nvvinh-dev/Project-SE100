using System.Runtime.CompilerServices;
using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.FarmTasks;

internal sealed class EvidenceFileReferenceSource(AppDbContext db, DbContextOptions<AppDbContext> options) : IFileReferenceSource
{
    public FileReferenceKind Kind => FileReferenceKind.Evidence;

    public async IAsyncEnumerable<string> ListObjectKeysAsync([EnumeratorCancellation] CancellationToken ct)
    {
        // D-57: đọc từng hộ trong ngữ cảnh riêng để vẫn áp dụng bộ lọc theo hộ.
        var householdIds = await db.Households.Select(h => h.Id).ToListAsync(ct);
        foreach (var householdId in householdIds)
        {
            await using var householdDb = new AppDbContext(options, CurrentUser.ForFileRestore(householdId));
            var photos = householdDb.FarmTaskAssignmentPhotos.Select(p => new { p.AssignmentId, p.ObjectKey });
            await foreach (var photo in photos.AsAsyncEnumerable().WithCancellation(ct))
            {
                if (ObjectKeys.IsEvidenceOf(photo.ObjectKey, householdId, photo.AssignmentId))
                {
                    yield return photo.ObjectKey;
                }
            }
        }
    }
}
