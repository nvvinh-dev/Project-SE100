namespace HouseholdFarm.Api.Features.Notifications;

/// <summary>
/// Nhóm người nhận của một sự kiện theo BR-NTF-03. Service tự loại người làm thao tác, tài khoản khóa và người ngoài phạm vi
/// quyền, rồi gộp trùng người (BR-NTF-02).
/// </summary>
public sealed record NotificationAudience
{
    private NotificationAudience()
    {
    }

    /// <summary>Người được nêu tên: người được giao, người giao, người được phân công, người bị đổi quyền.</summary>
    public IReadOnlyCollection<Guid> Users { get; private init; } = [];

    /// <summary>Người được nêu tên chỉ nhận khi là Chủ hộ hoặc Thành viên hộ (Nhân công không ghi vật tư, BR-TSK-13).</summary>
    public bool UsersMustBeHouseholdRole { get; private init; }

    /// <summary>
    /// Mùa vụ của đối tượng. Có thì người được nêu tên phải còn được phân công vào mùa vụ này mới nhận (Chủ hộ luôn thấy),
    /// vì người nhận được xét theo quyền tại thời điểm tạo.
    /// </summary>
    public Guid? SeasonId { get; private init; }

    public bool IncludeOwner { get; private init; }

    /// <summary>Chủ hộ và Thành viên hộ có quyền Quản lý kho.</summary>
    public bool IncludeStockManagers { get; private init; }

    /// <summary>Chủ hộ và Thành viên hộ được phân công vào <see cref="SeasonId"/>, không gồm Nhân công.</summary>
    public bool IncludeSeasonMembers { get; private init; }

    /// <summary>
    /// <c>TaskAssigned</c>, <c>TaskUpdated</c>, <c>TaskCancelled</c>: người được giao. <c>SeasonAssigned</c>: người được phân công.
    /// <c>PermissionsChanged</c>: người bị đổi (truyền <paramref name="seasonId"/> null).
    /// </summary>
    public static NotificationAudience ForUsers(Guid? seasonId, params Guid?[] userIds) => new()
    {
        Users = Distinct(userIds),
        SeasonId = seasonId,
    };

    /// <summary><c>TaskAccepted</c>, <c>TaskRejected</c>, <c>TaskCompleted</c>: người giao của lần giao và Chủ hộ.</summary>
    public static NotificationAudience ForUsersAndOwner(Guid? seasonId, params Guid?[] userIds) => new()
    {
        Users = Distinct(userIds),
        SeasonId = seasonId,
        IncludeOwner = true,
    };

    /// <summary><c>LowStock</c>: Chủ hộ và Thành viên hộ có quyền Quản lý kho.</summary>
    public static NotificationAudience ForStockManagers() => new()
    {
        IncludeStockManagers = true,
    };

    /// <summary><c>HarvestUpcoming</c>: Chủ hộ và Thành viên hộ được phân công vào mùa vụ.</summary>
    public static NotificationAudience ForSeasonMembers(Guid seasonId) => new()
    {
        SeasonId = seasonId,
        IncludeSeasonMembers = true,
    };

    /// <summary>
    /// <c>TaskUnrecordedSupply</c>: người được ghi vật tư theo BR-TSK-13, gồm Chủ hộ và Thành viên hộ là người tạo hoặc người được giao.
    /// </summary>
    public static NotificationAudience ForTaskSupplyRecorders(Guid seasonId, Guid? createdById, Guid? assigneeId) => new()
    {
        Users = Distinct([createdById, assigneeId]),
        UsersMustBeHouseholdRole = true,
        SeasonId = seasonId,
        IncludeOwner = true,
    };

    private static Guid[] Distinct(IEnumerable<Guid?> ids) =>
        ids.Where(id => id is not null).Select(id => id!.Value).Distinct().ToArray();
}
