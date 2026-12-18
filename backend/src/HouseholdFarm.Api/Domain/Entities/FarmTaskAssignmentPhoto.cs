using HouseholdFarm.Api.Domain.Common;

namespace HouseholdFarm.Api.Domain.Entities;

// Ảnh minh chứng gửi kèm khi từ chối việc. Chỉ ghi thêm nên không có cột sửa.
public class FarmTaskAssignmentPhoto : IHouseholdOwned, IAuditable
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid HouseholdId { get; set; }

    public Guid AssignmentId { get; set; }

    public string ObjectKey { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public int SizeBytes { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid CreatedById { get; set; }

    public FarmTaskAssignment Assignment { get; set; } = null!;
}
