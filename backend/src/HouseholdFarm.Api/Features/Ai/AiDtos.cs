using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Features.Ai;

/// <summary>Số lượt AI của hộ trong ngày hôm nay theo giờ Việt Nam (BR-AI-04).</summary>
public sealed record AIQuotaResponse(DateOnly UsageDate, int Used, int Limit, int Remaining);

/// <summary>Một cặp câu hỏi, câu trả lời trước đó trong phiên trò chuyện; hội thoại không lưu ở máy chủ.</summary>
public sealed record AssistantExchange(string Question, string Answer);

/// <param name="Question">Câu hỏi bằng tiếng Việt.</param>
/// <param name="History">Các lượt hỏi đáp trước trong phiên, cũ nhất trước; để trống khi bắt đầu phiên.</param>
public sealed record AskAssistantRequest(string Question, IReadOnlyList<AssistantExchange>? History);

/// <param name="Answer">Câu trả lời do AI tạo.</param>
/// <param name="Quota">Số lượt sau khi đã tính lượt này.</param>
public sealed record AskAssistantResponse(string Answer, AIQuotaResponse Quota);

/// <summary>Yêu cầu AI viết tóm tắt cho một mùa vụ đã chốt (FR-AI-01).</summary>
public sealed record CreateSeasonSummaryRequest(Guid SeasonId);

/// <summary>Lấy bản tóm tắt mới nhất của một mùa vụ (BR-AI-05).</summary>
public sealed record SeasonSummaryQuery
{
    public Guid SeasonId { get; init; }
}

/// <param name="Content">Nội dung do AI tạo.</param>
/// <param name="Model">Tên mô hình AI đã dùng.</param>
/// <param name="CreatedBeforeLastClose">
/// Bản này tạo trước lần chốt gần nhất (mùa vụ đã được mở lại rồi chốt lại), số liệu có thể đã thay đổi (BR-AI-05).
/// </param>
public sealed record SeasonSummaryResponse(
    Guid Id,
    Guid SeasonId,
    string Content,
    string Model,
    DateTime CreatedAt,
    bool CreatedBeforeLastClose);

/// <param name="Summary">Bản tóm tắt vừa tạo.</param>
/// <param name="Quota">Số lượt sau khi đã tính lượt này.</param>
public sealed record CreateSeasonSummaryResponse(SeasonSummaryResponse Summary, AIQuotaResponse Quota);

/// <param name="FarmTaskId">Công việc đang ghi kết quả.</param>
/// <param name="Text">Câu mô tả việc đã làm, ví dụ "hôm nay bón 5kg NPK cho thửa A".</param>
public sealed record CreateTaskEntryDraftRequest(Guid FarmTaskId, string Text);

/// <summary>Một dòng vật tư trong bản nháp kết quả công việc.</summary>
/// <param name="SupplyId">Vật tư của hộ khớp với tên AI đọc được; <c>null</c> khi không khớp, người dùng tự chọn.</param>
/// <param name="ReadName">Tên vật tư AI đọc được trong câu.</param>
/// <param name="ActualQuantity">Lượng theo đơn vị của vật tư; <c>null</c> khi câu không nêu hoặc nêu khác đơn vị.</param>
public sealed record TaskEntryDraftSupply(
    Guid? SupplyId,
    string? SupplyName,
    Unit? Unit,
    string ReadName,
    decimal? ActualQuantity);

/// <summary>
/// Bản nháp (<c>AIDraft</c>) kết quả công việc tách từ câu tự nhiên (FR-AI-03). Chưa có gì được lưu: người dùng xem, sửa rồi lưu
/// qua API ghi kết quả công việc như nhập tay (BR-AI-03).
/// </summary>
/// <param name="Quota">Số lượt sau khi đã tính lượt này.</param>
public sealed record TaskEntryDraftResponse(
    DateOnly? PerformedDate,
    int? ActualDurationMinutes,
    string? AbnormalNote,
    string? FieldNote,
    IReadOnlyList<TaskEntryDraftSupply> Supplies,
    AIQuotaResponse Quota);

/// <summary>Yêu cầu AI gợi ý lịch công việc ban đầu cho một mùa vụ (FR-AI-04).</summary>
public sealed record CreateTaskPlanDraftRequest(Guid SeasonId);

/// <summary>Một dòng vật tư dự kiến trong công việc AI gợi ý, luôn là vật tư đang dùng của hộ.</summary>
/// <param name="PlannedQuantity">Lượng theo đơn vị của vật tư; <c>null</c> khi AI không rõ, người dùng tự nhập.</param>
public sealed record TaskPlanDraftSupply(Guid SupplyId, string SupplyName, Unit Unit, decimal? PlannedQuantity);

/// <summary>Một công việc AI gợi ý; ngày dự kiến nằm trong khoảng của mùa vụ.</summary>
public sealed record TaskPlanDraftItem(
    FarmTaskType Type,
    string? TypeOther,
    DateOnly ScheduledDate,
    string? Note,
    IReadOnlyList<TaskPlanDraftSupply> Supplies);

/// <summary>
/// Bản nháp (<c>AIDraft</c>) lịch công việc của mùa vụ (FR-AI-04). Chưa có gì được lưu: người dùng chọn, sửa rồi tạo từng công việc
/// qua API tạo công việc như nhập tay (BR-AI-03).
/// </summary>
/// <param name="HasSourceData">
/// <c>false</c> khi cây chưa có thông tin tham khảo và hộ chưa có công việc của mùa trước cùng cây: AI không được gọi, không tính lượt.
/// </param>
/// <param name="Quota">Số lượt sau yêu cầu này.</param>
public sealed record TaskPlanDraftResponse(
    bool HasSourceData,
    IReadOnlyList<TaskPlanDraftItem> Tasks,
    AIQuotaResponse Quota);
