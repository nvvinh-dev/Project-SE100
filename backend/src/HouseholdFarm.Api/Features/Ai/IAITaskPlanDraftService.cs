namespace HouseholdFarm.Api.Features.Ai;

/// <summary>Gợi ý lịch công việc ban đầu cho mùa vụ (FR-AI-04). Chỉ tạo bản nháp, không lưu gì (BR-AI-03).</summary>
public interface IAITaskPlanDraftService
{
    /// <summary>
    /// AI đề xuất danh sách công việc dựa trên thông tin tham khảo của cây và công việc các mùa trước cùng cây trong hộ.
    /// Chỉ Chủ hộ; mùa vụ phải cho phép tạo công việc. Tính một lượt <c>TaskPlanDraft</c>; hộ chưa có dữ liệu để gợi ý thì
    /// không gọi AI, không tính lượt.
    /// Lỗi: <c>FORBIDDEN</c>, <c>NOT_FOUND</c>, <c>SEASON_INVALID_STATE</c>, <c>AI_QUOTA_EXCEEDED</c>, <c>AI_UNAVAILABLE</c>.
    /// </summary>
    Task<TaskPlanDraftResponse> CreateAsync(CreateTaskPlanDraftRequest request, CancellationToken ct);
}
