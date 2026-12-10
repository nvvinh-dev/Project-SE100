using System.Text.Json;
using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Persistence;
using HouseholdFarm.Api.Common.Time;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Reports.Common;
using HouseholdFarm.Api.Features.Seasons;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.Ai;

public sealed class AITaskEntryDraftService(
    AppDbContext db,
    IAIClient aiClient,
    IAIUsageService usage,
    ISeasonStateGuard seasonStateGuard,
    ICurrentUser currentUser,
    IAppClock clock,
    ILogger<AITaskEntryDraftService> logger) : IAITaskEntryDraftService
{
    // Khớp giới hạn của form ghi kết quả công việc.
    private const int NoteMaxLength = 2000;

    private const int MaxSupplies = 20;

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task<TaskEntryDraftResponse> CreateAsync(CreateTaskEntryDraftRequest request, CancellationToken ct)
    {
        // BR-AI-01: Nhân công không dùng tính năng AI.
        currentUser.EnsureNotWorker();

        var task = await db.FarmTasks
            .AsNoTracking()
            .VisibleTo(currentUser)
            .Where(t => t.Id == request.FarmTaskId)
            .Select(t => new
            {
                t.SeasonId,
                t.Type,
                t.TypeOther,
                t.ScheduledDate,
                t.Status,
                t.CreatedById,
                t.AssigneeId,
                CropName = t.Season.Crop.Name,
                PlotCode = t.Season.Plot.Code,
                PlannedSupplyIds = t.SupplyUsages.Select(u => u.SupplyId).ToList(),
            })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("công việc");

        // Ma trận quyền nhóm AI, ghi chú 5: chỉ tạo bản nháp cho công việc người đó được ghi kết quả.
        if (currentUser.Role == UserRole.Member
            && task.CreatedById != currentUser.UserId
            && task.AssigneeId != currentUser.UserId)
        {
            throw new AppException(
                ErrorCodes.Forbidden,
                "Thành viên hộ chỉ được ghi kết quả cho công việc do mình tạo hoặc được giao cho mình.");
        }

        if (task.Status == FarmTaskStatus.Cancelled)
        {
            throw new AppException(ErrorCodes.TaskInvalidState, "Không thể ghi kết quả cho công việc đã hủy.");
        }

        // BR-SEA-10: mùa vụ không đang canh tác thì không lưu được kết quả, nên không tạo bản nháp để khỏi mất lượt AI.
        await seasonStateGuard.EnsureOperationAllowedAsync(
            task.SeasonId, SeasonOperation.RecordFarmTaskResult, forUpdate: false, ct);

        await usage.EnsureAvailableAsync(ct);

        var supplies = await db.Supplies
            .AsNoTracking()
            .Where(s => s.Status == RecordStatus.Active || task.PlannedSupplyIds.Contains(s.Id))
            .OrderBy(s => s.Code)
            .Select(s => new { s.Id, s.Code, s.Name, s.Unit })
            .ToListAsync(ct);

        var today = clock.Today;

        // Chỉ gửi loại việc, cây, mã thửa và danh mục vật tư; không gửi tên người, số điện thoại (BR-AI-07).
        var context = new
        {
            homNay = today.ToString("yyyy-MM-dd"),
            congViec = new
            {
                loaiViec = task.Type == FarmTaskType.Other ? task.TypeOther ?? "Khác" : task.Type.ToString(),
                ngayDuKien = task.ScheduledDate.ToString("yyyy-MM-dd"),
                cayTrong = task.CropName,
                maThua = task.PlotCode,
            },
            vatTuCuaHo = supplies.Select(s => new
            {
                ma = s.Code,
                ten = s.Name,
                donVi = ReportLabels.Of(s.Unit),
                duKienChoViecNay = task.PlannedSupplyIds.Contains(s.Id),
            }),
            cau = request.Text.Trim(),
        };

        var reply = await aiClient.GenerateAsync(
            new AIRequest(Instruction, [new AIUserTurn(JsonSerializer.Serialize(context, _json))], []),
            ct);
        var parsed = Parse(reply.Text);
        logger.LogInformation("Tạo bản nháp AI kết quả công việc {FarmTaskId}", request.FarmTaskId);

        var byCode = supplies.ToDictionary(s => s.Code, StringComparer.OrdinalIgnoreCase);
        var draftSupplies = (parsed.Supplies ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s.ReadName) || !string.IsNullOrWhiteSpace(s.SupplyCode))
            .Take(MaxSupplies)
            .Select(s =>
            {
                // Vật tư không khớp thì để trống kèm tên AI đọc được để người dùng tự chọn.
                var match = s.SupplyCode is { } code && byCode.TryGetValue(code, out var found) ? found : null;
                return new TaskEntryDraftSupply(
                    match?.Id,
                    match?.Name,
                    match?.Unit,
                    (s.ReadName ?? match?.Name ?? string.Empty).Trim(),
                    s.Quantity is > 0m ? s.Quantity : null);
            })
            .ToList();

        // BR-AI-04: tính lượt khi dịch vụ AI đã trả kết quả. BR-AI-03: không lưu bản nháp.
        var quota = await usage.RecordAsync(AIFeature.TaskEntryDraft, ct);
        return new TaskEntryDraftResponse(
            parsed.PerformedDate is { } date && date <= today ? date : null,
            parsed.ActualDurationMinutes is > 0 ? parsed.ActualDurationMinutes : null,
            Limit(parsed.AbnormalNote),
            Limit(parsed.FieldNote),
            draftSupplies,
            quota);
    }

    private static string? Limit(string? note)
    {
        var trimmed = note?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length <= NoteMaxLength ? trimmed : trimmed[..NoteMaxLength];
    }

    // Model đôi khi bọc JSON trong khối ```json; trả không đúng cấu trúc thì coi như dịch vụ AI không dùng được lần này.
    private static ParsedDraft Parse(string? text)
    {
        var json = text?.Trim() ?? string.Empty;
        var start = json.IndexOf('{');
        var end = json.LastIndexOf('}');
        try
        {
            if (start < 0 || end <= start)
            {
                throw new JsonException();
            }

            return JsonSerializer.Deserialize<ParsedDraft>(json[start..(end + 1)], _json) ?? throw new JsonException();
        }
        catch (JsonException)
        {
            throw new AppException(
                ErrorCodes.AIUnavailable,
                "AI chưa đọc được câu này. Thử viết lại rõ hơn hoặc nhập tay; các chức năng khác vẫn dùng bình thường.");
        }
    }

    private sealed record ParsedDraft(
        DateOnly? PerformedDate,
        int? ActualDurationMinutes,
        string? AbnormalNote,
        string? FieldNote,
        IReadOnlyList<ParsedSupply>? Supplies);

    private sealed record ParsedSupply(string? SupplyCode, string? ReadName, decimal? Quantity);

    // FR-AI-03: chỉ tách thông tin có trong câu, không bịa thêm.
    private const string Instruction = """
        Bạn tách câu mô tả công việc đồng áng đã làm thành bản nháp kết quả công việc. Dữ liệu vào là JSON gồm ngày hôm nay (homNay),
        công việc đang ghi kết quả, danh mục vật tư của hộ (vatTuCuaHo) và câu người dùng viết (cau).
        Chỉ trả về đúng một đối tượng JSON, không giải thích, không markdown, theo mẫu:
        {"performedDate":"yyyy-MM-dd hoặc null","actualDurationMinutes":số nguyên hoặc null,"abnormalNote":"chuỗi hoặc null",
         "fieldNote":"chuỗi hoặc null","supplies":[{"supplyCode":"mã vật tư hoặc null","readName":"tên vật tư đọc được trong câu","quantity":số hoặc null}]}
        Quy tắc:
        1. Chỉ điền thông tin có trong câu; không có thì để null (giá trị null của JSON, không phải chuỗi). Không bịa số liệu.
        2. performedDate: "hôm nay" là homNay, "hôm qua" là homNay trừ 1 ngày; không được sau homNay.
        3. actualDurationMinutes: đổi giờ sang phút (1 tiếng rưỡi = 90).
        4. Vật tư: so tên trong câu với vatTuCuaHo, ưu tiên vật tư có duKienChoViecNay = true; khớp thì ghi supplyCode là ma,
           không chắc chắn thì supplyCode null. quantity theo đúng donVi của vật tư đã khớp; câu nêu đơn vị khác thì quantity null,
           không tự quy đổi.
        5. abnormalNote: điều bất thường người dùng nêu (sâu bệnh thấy được, hư hỏng, thiếu vật tư...), không tự chẩn đoán.
           fieldNote: thời tiết, tình trạng ruộng và ghi chú khác.
        """;
}
