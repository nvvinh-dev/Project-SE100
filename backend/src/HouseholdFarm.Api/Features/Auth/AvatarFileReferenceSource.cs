using System.Runtime.CompilerServices;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.Auth;

internal sealed class AvatarFileReferenceSource(AppDbContext db) : IFileReferenceSource
{
    public FileReferenceKind Kind => FileReferenceKind.Avatar;

    public async IAsyncEnumerable<string> ListObjectKeysAsync([EnumeratorCancellation] CancellationToken ct)
    {
        // D-57: khi khôi phục cần cả ảnh tài khoản bị khóa và tài khoản không thuộc hộ.
        var avatars = db.Users
            .Where(u => u.AvatarObjectKey != null)
            .Select(u => new { u.Id, Key = u.AvatarObjectKey! });
        await foreach (var avatar in avatars.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (ObjectKeys.IsAvatarOf(avatar.Key, avatar.Id))
            {
                yield return avatar.Key;
            }
        }
    }
}
