using HouseholdFarm.Api.Common.Responses;
using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Features.FarmTasks;

public sealed record FarmTaskAssignmentListItem(
    Guid Id,
    Guid AssignedById,
    string AssignedByName,
    Guid AssigneeId,
    string AssigneeName,
    FarmTaskAssignmentStatus Status,
    DateTime CreatedAt,
    DateTime? AcceptedAt,
    DateTime? RejectedAt,
    DateTime? ClosedAt,
    string? RejectReason,
    IReadOnlyList<Guid> PhotoIds);

public sealed class RejectFarmTaskRequest
{
    public string? Reason { get; init; }

    public uint? Version { get; init; }

    public List<IFormFile> Photos { get; init; } = [];
}

/// <summary>Một người có thể được giao công việc trong mùa vụ (BR-TSK-02).</summary>
public sealed record FarmTaskAssigneeOption(
    Guid UserId,
    string? UserCode,
    string FullName,
    UserRole Role);

/// <summary>Vật tư dự kiến dùng cho một công việc (FR-TSK-01, FR-TSK-03).</summary>
public sealed record FarmTaskPlannedSupplyInput(
    Guid? SupplyId,
    decimal? PlannedQuantity);

/// <summary>Tạo công việc canh tác đơn lẻ hoặc nhóm lặp theo chu kỳ cố định (FR-TSK-01, FR-TSK-02, FR-SEA-05). Công việc mới luôn ở trạng thái Pending.</summary>
public sealed record CreateFarmTaskRequest(
    Guid SeasonId,
    FarmTaskType? Type,
    string? TypeOther,
    DateOnly? ScheduledDate,
    Guid? AssigneeId,
    int? PlannedDurationMinutes,
    string? Note,
    IReadOnlyList<FarmTaskPlannedSupplyInput>? Supplies,
    int? RecurrenceIntervalDays = null);

/// <summary>Sửa công việc khi chưa thực hiện (FR-TSK-03, BR-TSK-01).</summary>
public sealed record UpdateFarmTaskRequest(
    FarmTaskType? Type,
    string? TypeOther,
    DateOnly? ScheduledDate,
    Guid? AssigneeId,
    int? PlannedDurationMinutes,
    string? Note,
    IReadOnlyList<FarmTaskPlannedSupplyInput>? Supplies,
    uint Version);

/// <summary>Hủy một công việc hoặc toàn bộ công việc chưa làm trong nhóm lặp (FR-TSK-03, FR-TSK-11, BR-TSK-01, BR-TSK-04).</summary>
public sealed record CancelFarmTaskRequest(
    uint Version,
    bool IncludeRecurrenceGroup = false);

/// <summary>Vật tư thực tế sử dụng khi ghi kết quả công việc (FR-TSK-04, FR-TSK-05).</summary>
public sealed record FarmTaskActualSupplyInput(
    Guid? SupplyId,
    decimal? ActualQuantity);

/// <summary>Ghi hoặc bổ sung kết quả thực hiện công việc (FR-TSK-04..07, FR-TSK-10).</summary>
public sealed record RecordFarmTaskResultRequest(
    FarmTaskStatus? Status,
    DateOnly? PerformedDate,
    int? ActualDurationMinutes,
    string? AbnormalNote,
    string? FieldNote,
    IReadOnlyList<FarmTaskActualSupplyInput>? Supplies,
    string? Reason,
    uint Version);

/// <summary>Kết quả hủy nhóm công việc lặp (FR-TSK-11, BR-TSK-04).</summary>
public sealed record CancelRecurrenceGroupResponse(
    Guid RecurrenceGroupId,
    int CancelledCount);

/// <summary>Một dòng vật tư gắn với công việc dành cho Chủ hộ và Thành viên hộ.</summary>
public sealed record FarmTaskSupplyUsageItem(
    Guid Id,
    Guid SupplyId,
    string SupplyName,
    Unit Unit,
    decimal? PlannedQuantity,
    decimal? ActualQuantity,
    Guid? StockTransactionId,
    string? StockTransactionCode,
    decimal CurrentStock,
    decimal MinStockLevel);

/// <summary>Chi tiết công việc canh tác dành cho Chủ hộ và Thành viên hộ.</summary>
public sealed record FarmTaskResponse(
    Guid Id,
    string Code,
    Guid SeasonId,
    string SeasonCode,
    Guid PlotId,
    string PlotCode,
    string? PlotLocationDescription,
    Guid CropId,
    string CropCode,
    string CropName,
    Guid? AssigneeId,
    string? AssigneeCode,
    string? AssigneeName,
    FarmTaskType Type,
    string? TypeOther,
    DateOnly ScheduledDate,
    int? PlannedDurationMinutes,
    string? Note,
    FarmTaskStatus Status,
    bool IsOverdue,
    DateOnly? PerformedDate,
    int? ActualDurationMinutes,
    string? AbnormalNote,
    string? FieldNote,
    DateTime? CompletedAt,
    DateTime? CancelledAt,
    Guid? RecurrenceGroupId,
    DateTime CreatedAt,
    Guid CreatedById,
    string? CreatedByCode,
    string? CreatedByName,
    DateTime? UpdatedAt,
    uint Version,
    IReadOnlyList<FarmTaskSupplyUsageItem> SupplyUsages,
    FarmTaskCurrentAssignment? CurrentAssignment);

/// <summary>
/// Lần giao hiện tại của công việc (FR-TSK-13): người giao lần này có thể khác người tạo. Để trống khi công việc chưa giao người
/// hoặc đã kết thúc. Không chứa lịch sử các lần giao trước (BR-TSK-18).
/// </summary>
public sealed record FarmTaskCurrentAssignment(
    Guid Id,
    FarmTaskAssignmentStatus Status,
    Guid AssignedById,
    string? AssignedByName,
    DateTime? AcceptedAt);

/// <summary>Một dòng vật tư dự kiến ở chế độ Nhân công (BR-USR-14: không có tồn kho, đơn giá, tiền).</summary>
public sealed record WorkerFarmTaskSupplyItem(
    Guid Id,
    Guid SupplyId,
    string SupplyName,
    Unit Unit,
    decimal? PlannedQuantity);

/// <summary>Chi tiết công việc rút gọn dành cho Nhân công (FR-TSK-10, BR-USR-14).</summary>
public sealed record WorkerFarmTaskResponse(
    Guid Id,
    string Code,
    Guid SeasonId,
    string SeasonCode,
    Guid PlotId,
    string PlotCode,
    string? PlotLocationDescription,
    Guid CropId,
    string CropCode,
    string CropName,
    Guid? AssigneeId,
    string? AssigneeCode,
    string? AssigneeName,
    FarmTaskType Type,
    string? TypeOther,
    DateOnly ScheduledDate,
    int? PlannedDurationMinutes,
    string? Note,
    FarmTaskStatus Status,
    bool IsOverdue,
    DateOnly? PerformedDate,
    int? ActualDurationMinutes,
    string? AbnormalNote,
    string? FieldNote,
    DateTime? CompletedAt,
    DateTime? UpdatedAt,
    uint Version,
    IReadOnlyList<WorkerFarmTaskSupplyItem> SupplyUsages,
    FarmTaskCurrentAssignment? CurrentAssignment);

/// <summary>Một dòng của danh sách công việc canh tác (FR-TSK-09).</summary>
public sealed record FarmTaskListItem(
    Guid Id,
    string Code,
    Guid SeasonId,
    string SeasonCode,
    Guid PlotId,
    string PlotCode,
    string? PlotLocationDescription,
    Guid CropId,
    string CropCode,
    string CropName,
    FarmTaskType Type,
    string? TypeOther,
    DateOnly ScheduledDate,
    int? PlannedDurationMinutes,
    Guid? AssigneeId,
    string? AssigneeCode,
    string? AssigneeName,
    FarmTaskStatus Status,
    bool IsOverdue,
    DateOnly? PerformedDate,
    Guid? RecurrenceGroupId,
    bool HasUnrecordedSupplyUsage,
    IReadOnlyList<string> UnrecordedSupplyNames);

/// <summary>Tham số tìm kiếm, lọc danh sách công việc (FR-TSK-09).</summary>
public sealed record FarmTaskQuery : PageQuery
{
    public static readonly IReadOnlyList<string> SortFields = ["scheduledDate", "status", "createdAt"];

    public Guid? SeasonId { get; init; }

    public Guid? AssigneeId { get; init; }

    public FarmTaskStatus? Status { get; init; }

    public bool? IsOverdue { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    /// <summary>Chỉ lấy công việc được giao cho chính người đang đăng nhập.</summary>
    public bool Mine { get; init; }

    /// <summary>Chỉ lấy công việc đã hoàn thành nhưng còn vật tư dự kiến chưa ghi lượng thực dùng (FR-TSK-12, BR-TSK-13).</summary>
    public bool UnrecordedSupply { get; init; }
}

/// <summary>Nhắc việc theo mốc ngày Việt Nam: Trễ hạn, Hôm nay, Sắp tới (FR-TSK-08, BR-TSK-12).</summary>
public sealed record FarmTaskRemindersResponse(
    DateOnly AsOfDate,
    int UpcomingDays,
    int OverdueCount,
    int TodayCount,
    int UpcomingCount,
    IReadOnlyList<FarmTaskListItem> Overdue,
    IReadOnlyList<FarmTaskListItem> Today,
    IReadOnlyList<FarmTaskListItem> Upcoming);
