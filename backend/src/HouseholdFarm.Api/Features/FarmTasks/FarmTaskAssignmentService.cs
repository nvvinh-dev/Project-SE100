using HouseholdFarm.Api.Common.Time;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.FarmTasks;

public sealed class FarmTaskAssignmentService(AppDbContext db, IAppClock clock) : IFarmTaskAssignmentService
{
    public async Task CloseOpenAssignmentsAsync(IReadOnlyCollection<Guid> farmTaskIds, CancellationToken ct)
    {
        if (farmTaskIds.Count == 0)
        {
            return;
        }

        var openAssignments = await db.FarmTaskAssignments
            .Where(a => farmTaskIds.Contains(a.FarmTaskId)
                        && (a.Status == FarmTaskAssignmentStatus.Pending || a.Status == FarmTaskAssignmentStatus.Accepted))
            .ToListAsync(ct);

        var now = clock.UtcNow;
        foreach (var assignment in openAssignments)
        {
            assignment.Status = FarmTaskAssignmentStatus.Closed;
            assignment.ClosedAt = now;
        }
    }
}
