using HouseholdFarm.Api.Domain.Common;
using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Domain.Entities;

// Không có cột chung trừ household_id: chỉ read_at đổi và chỉ người nhận đổi được, người nhận xóa thật được.
public class Notification : IHouseholdOwned
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid HouseholdId { get; set; }

    public Guid RecipientId { get; set; }

    public NotificationType Type { get; set; }

    /// <summary>Id đối tượng liên quan, loại đối tượng suy ra từ <see cref="Type"/>; không phải khóa ngoại.</summary>
    public Guid? TargetId { get; set; }

    public string Message { get; set; } = string.Empty;

    /// <summary>Người làm thao tác sinh thông báo; trống với thông báo theo thời gian.</summary>
    public Guid? ActorId { get; set; }

    public string? DedupKey { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? ReadAt { get; set; }

    public ApplicationUser Recipient { get; set; } = null!;

    public ApplicationUser? Actor { get; set; }
}
