using HouseholdFarm.Api.Common.Time;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.FarmTasks;

public sealed class FarmTaskAssignmentService(AppDbContext db, IAppClock clock) : IFarmTaskAssignmentService
{
    public async Task CloseOpenAssignmentsAsync(
        IReadOnlyCollection<Guid> farmTaskIds,
        CancellationToken ct,
        Guid? assigneeId = null)
    {
        if (farmTaskIds.Count == 0)
        {
            return;
        }

        var query = db.FarmTaskAssignments
            .Where(a => farmTaskIds.Contains(a.FarmTaskId)
                        && (a.Status == FarmTaskAssignmentStatus.Pending || a.Status == FarmTaskAssignmentStatus.Accepted));

        if (assigneeId.HasValue)
        {
            query = query.Where(a => a.AssigneeId == assigneeId.Value);
        }

        var openAssignments = await query.ToListAsync(ct);

        var now = clock.UtcNow;
        foreach (var assignment in openAssignments)
        {
            assignment.Status = FarmTaskAssignmentStatus.Closed;
            assignment.ClosedAt = now;
        }
    }
}
