namespace HouseholdFarm.Api.Features.Ai;

/// <summary>
/// Tóm tắt và so sánh mùa vụ bằng AI (FR-AI-01). Chỉ Chủ hộ và Thành viên hộ có quyền Quản lý tài chính, kể cả mùa vụ
/// ngoài phân công (BR-USR-13); quyền xem như quyền tạo (BR-AI-05).
/// </summary>
public interface IAISeasonSummaryService
{
    /// <summary>
    /// AI viết bản tóm tắt mới cho mùa vụ <c>Closed</c> từ số liệu sản lượng, tài chính và mùa trước cùng thửa (BR-RPT-11);
    /// lưu kèm tên mô hình, tính một lượt <c>SeasonSummary</c>. Các bản cũ vẫn giữ.
    /// Lỗi: <c>FORBIDDEN</c>, <c>NOT_FOUND</c>, <c>SEASON_INVALID_STATE</c>, <c>AI_QUOTA_EXCEEDED</c>, <c>AI_UNAVAILABLE</c>.
    /// </summary>
    Task<CreateSeasonSummaryResponse> CreateAsync(CreateSeasonSummaryRequest request, CancellationToken ct);

    /// <summary>
    /// Bản tóm tắt mới nhất; <c>null</c> khi chưa có hoặc mùa vụ không còn <c>Closed</c> (BR-AI-05).
    /// Lỗi: <c>FORBIDDEN</c>, <c>NOT_FOUND</c>.
    /// </summary>
    Task<SeasonSummaryResponse?> GetLatestAsync(SeasonSummaryQuery query, CancellationToken ct);
}
