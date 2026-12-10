using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HouseholdFarm.Api.Features.Ai;

// Kiểm tra quyền, giới hạn lượt nằm trong service (BR-AI-01, BR-AI-04).
[ApiController]
[Route("api/ai")]
[Authorize]
public sealed class AiController(
    IAIUsageService usageService,
    IAIAssistantService assistantService,
    IAISeasonSummaryService seasonSummaryService,
    IAITaskEntryDraftService taskEntryDraftService,
    IAITaskPlanDraftService taskPlanDraftService) : ControllerBase
{
    /// <summary>Số lượt AI đã dùng và còn lại hôm nay của hộ.</summary>
    [HttpGet("quota")]
    public async Task<ActionResult<AIQuotaResponse>> GetQuotaAsync(CancellationToken ct) =>
        Ok(await usageService.GetQuotaAsync(ct));

    /// <summary>Hỏi trợ lý AI về dữ liệu của hộ (FR-AI-02).</summary>
    [HttpPost("assistant")]
    public async Task<ActionResult<AskAssistantResponse>> AskAssistantAsync(AskAssistantRequest request, CancellationToken ct) =>
        Ok(await assistantService.AskAsync(request, ct));

    /// <summary>AI viết tóm tắt mới cho mùa vụ đã chốt (FR-AI-01).</summary>
    [HttpPost("season-summaries")]
    public async Task<ActionResult<CreateSeasonSummaryResponse>> CreateSeasonSummaryAsync(
        CreateSeasonSummaryRequest request,
        CancellationToken ct) =>
        Ok(await seasonSummaryService.CreateAsync(request, ct));

    /// <summary>Bản tóm tắt mới nhất của mùa vụ; không có thì <c>data</c> là <c>null</c> (BR-AI-05).</summary>
    [HttpGet("season-summaries")]
    public async Task<ActionResult<SeasonSummaryResponse?>> GetSeasonSummaryAsync(
        [FromQuery] SeasonSummaryQuery query,
        CancellationToken ct) =>
        Ok(await seasonSummaryService.GetLatestAsync(query, ct));

    /// <summary>Tách câu tự nhiên thành bản nháp kết quả công việc; không lưu gì (FR-AI-03, BR-AI-03).</summary>
    [HttpPost("task-entry-drafts")]
    public async Task<ActionResult<TaskEntryDraftResponse>> CreateTaskEntryDraftAsync(
        CreateTaskEntryDraftRequest request,
        CancellationToken ct) =>
        Ok(await taskEntryDraftService.CreateAsync(request, ct));

    /// <summary>AI gợi ý lịch công việc ban đầu cho mùa vụ; không lưu gì (FR-AI-04, BR-AI-03).</summary>
    [HttpPost("task-plan-drafts")]
    public async Task<ActionResult<TaskPlanDraftResponse>> CreateTaskPlanDraftAsync(
        CreateTaskPlanDraftRequest request,
        CancellationToken ct) =>
        Ok(await taskPlanDraftService.CreateAsync(request, ct));
}
