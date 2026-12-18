using HouseholdFarm.Api.Domain.Common;
using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Domain.Entities;

public class Customer : IHouseholdOwned, IAuditable, IVersioned, ILookupCoded
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid HouseholdId { get; set; }

    // Mã tra cứu (BR-GEN-15), hệ thống cấp khi lưu bản ghi mới.
    public string Code { get; set; } = null!;

    public string Name { get; set; } = string.Empty;

    public string? Phone { get; set; }

    public string? Note { get; set; }

    public RecordStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid CreatedById { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public Guid? UpdatedById { get; set; }

    public uint Version { get; set; }
}
