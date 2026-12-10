namespace HouseholdFarm.Api.Features.Ai;

/// <summary>Nhập kết quả công việc bằng câu tự nhiên (FR-AI-03). Chỉ tạo bản nháp, không lưu gì (BR-AI-03).</summary>
public interface IAITaskEntryDraftService
{
    /// <summary>
    /// AI tách câu thành bản nháp kết quả công việc kèm vật tư đã dùng, khớp với vật tư của hộ. Chỉ cho công việc người đó
    /// được ghi kết quả; Nhân công không dùng. Tính một lượt <c>TaskEntryDraft</c>.
    /// Lỗi: <c>FORBIDDEN</c>, <c>NOT_FOUND</c>, <c>TASK_INVALID_STATE</c>, <c>SEASON_INVALID_STATE</c>,
    /// <c>AI_QUOTA_EXCEEDED</c>, <c>AI_UNAVAILABLE</c>.
    /// </summary>
    Task<TaskEntryDraftResponse> CreateAsync(CreateTaskEntryDraftRequest request, CancellationToken ct);
}
