using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Persistence;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Features.Households;

public static class MemberVisibility
{
    /// <summary>
    /// Những người trong hộ mà người đang đăng nhập xem được ở danh sách người trong hộ (dòng "Xem danh sách người trong hộ"
    /// của ma trận phân quyền): Chủ hộ thấy cả hộ; Thành viên hộ thấy Chủ hộ và người cùng được phân công vào mùa vụ của mình;
    /// Nhân công, Quản trị hệ thống không thấy ai.
    /// </summary>
    /// <remarks>Dùng chung cho danh sách người trong hộ và quyền xem ảnh đại diện (BR-USR-18), để hai nơi không lệch nhau.</remarks>
    public static IQueryable<ApplicationUser> VisibleInMemberList(
        this IQueryable<ApplicationUser> users,
        AppDbContext db,
        ICurrentUser currentUser)
    {
        users = users.InCurrentHousehold(currentUser);

        return currentUser.Role switch
        {
            UserRole.Owner => users,
            UserRole.Member => VisibleToMember(users, db, currentUser.UserId),
            _ => users.Where(_ => false),
        };
    }

    private static IQueryable<ApplicationUser> VisibleToMember(IQueryable<ApplicationUser> users, AppDbContext db, Guid me)
    {
        var mySeasonIds = db.SeasonAssignments.Where(a => a.UserId == me).Select(a => a.SeasonId);
        return users.Where(u => u.Role == UserRole.Owner
            || db.SeasonAssignments.Any(a => a.UserId == u.Id && mySeasonIds.Contains(a.SeasonId)));
    }
}
