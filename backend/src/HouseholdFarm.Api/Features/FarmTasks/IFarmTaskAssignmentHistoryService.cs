using HouseholdFarm.Api.Common.Storage;

namespace HouseholdFarm.Api.Features.FarmTasks;

public interface IFarmTaskAssignmentHistoryService
{
    Task<IReadOnlyList<FarmTaskAssignmentListItem>> GetListAsync(Guid farmTaskId, CancellationToken ct);

    Task<StoredFile> GetPhotoAsync(Guid id, CancellationToken ct);
}
