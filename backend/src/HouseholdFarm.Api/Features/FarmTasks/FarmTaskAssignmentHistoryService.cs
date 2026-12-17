using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Persistence;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.FarmTasks;

public sealed class FarmTaskAssignmentHistoryService(
    AppDbContext db,
    ICurrentUser currentUser,
    IFileStorage storage) : IFarmTaskAssignmentHistoryService
{
    // BR-TSK-18: quyền xem ảnh và lịch sử cùng phụ thuộc vào người giao từng lần, không phải người tạo việc.
    private IQueryable<FarmTaskAssignment> VisibleAssignments()
    {
        currentUser.EnsureAuthenticated();
        var assignments = db.FarmTaskAssignments.AsNoTracking();
        if (currentUser.Role == UserRole.Owner)
        {
            return assignments;
        }

        if (currentUser.Role != UserRole.Member)
        {
            return assignments.Where(_ => false);
        }

        var tasks = db.FarmTasks.VisibleTo(currentUser);
        return assignments.Where(a => a.AssignedById == currentUser.UserId && tasks.Any(t => t.Id == a.FarmTaskId));
    }

    public async Task<IReadOnlyList<FarmTaskAssignmentListItem>> GetListAsync(Guid farmTaskId, CancellationToken ct)
    {
        var assignments = VisibleAssignments();
        if (currentUser.Role is not (UserRole.Owner or UserRole.Member)
            || !await db.FarmTasks.VisibleTo(currentUser).AnyAsync(t => t.Id == farmTaskId, ct))
        {
            throw AppException.NotFound("công việc");
        }

        var users = db.Users.InCurrentHousehold(currentUser);
        return await (
            from a in assignments
            join sender in users on a.AssignedById equals sender.Id
            join recipient in users on a.AssigneeId equals recipient.Id
            where a.FarmTaskId == farmTaskId
            orderby a.CreatedAt descending, a.Id descending
            select new FarmTaskAssignmentListItem(
                a.Id, sender.Id, sender.FullName, recipient.Id, recipient.FullName,
                a.Status, a.CreatedAt, a.AcceptedAt, a.RejectedAt, a.ClosedAt, a.RejectReason,
                a.Photos.OrderBy(p => p.Id).Select(p => p.Id).ToList()))
            .ToListAsync(ct);
    }

    public async Task<StoredFile> GetPhotoAsync(Guid id, CancellationToken ct)
    {
        var assignments = VisibleAssignments();
        var photo = await db.FarmTaskAssignmentPhotos.AsNoTracking()
            .Where(p => p.Id == id && assignments.Any(a => a.Id == p.AssignmentId))
            .Select(p => new { p.HouseholdId, p.AssignmentId, p.ObjectKey })
            .SingleOrDefaultAsync(ct);
        if (photo is null || !ObjectKeys.IsEvidenceOf(photo.ObjectKey, photo.HouseholdId, photo.AssignmentId))
        {
            throw AppException.NotFound("ảnh minh chứng");
        }

        return await storage.ReadAsync(photo.ObjectKey, ct) ?? throw AppException.NotFound("ảnh minh chứng");
    }
}
