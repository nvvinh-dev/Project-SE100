using HouseholdFarm.Api.Domain.Common;
using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Domain.Entities;

// Một lần giao công việc cho một người. Các lần đã kết thúc là lịch sử giao việc của công việc (BR-TSK-14).
public class FarmTaskAssignment : IHouseholdOwned, IAuditable, IVersioned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid HouseholdId { get; set; }

    public Guid FarmTaskId { get; set; }

    public Guid AssigneeId { get; set; }

    // Người chọn người thực hiện ở lần giao này, khác người tạo công việc khi việc được giao lại.
    public Guid AssignedById { get; set; }

    public FarmTaskAssignmentStatus Status { get; set; }

    public DateTime? AcceptedAt { get; set; }

    public DateTime? RejectedAt { get; set; }

    public string? RejectReason { get; set; }

    public DateTime? ClosedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid CreatedById { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public Guid? UpdatedById { get; set; }

    public uint Version { get; set; }

    public FarmTask FarmTask { get; set; } = null!;

    public ApplicationUser Assignee { get; set; } = null!;

    public ApplicationUser AssignedBy { get; set; } = null!;

    public List<FarmTaskAssignmentPhoto> Photos { get; set; } = [];
}
