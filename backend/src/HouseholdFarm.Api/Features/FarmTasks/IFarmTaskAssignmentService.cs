namespace HouseholdFarm.Api.Features.FarmTasks;

/// <summary>
/// Cho module khác kết thúc lần giao việc khi chính module đó đổi công việc (thu hồi phân công, chốt hoặc hủy mùa vụ).
/// </summary>
public interface IFarmTaskAssignmentService
{
    /// <summary>
    /// Chuyển lần giao đang mở của các công việc sang <c>Closed</c> (BR-TSK-14, BR-USR-12). Chỉ đánh dấu trên các dòng đang theo dõi,
    /// người gọi tự lưu trong giao dịch database của thao tác trên công việc.
    /// Khi truyền <paramref name="assigneeId"/>, chỉ đóng lần giao thuộc đúng người đó.
    /// </summary>
    Task CloseOpenAssignmentsAsync(IReadOnlyCollection<Guid> farmTaskIds, CancellationToken ct, Guid? assigneeId = null);
}
