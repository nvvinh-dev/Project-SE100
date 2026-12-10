using System.Globalization;
using System.Text.Json;
using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Persistence;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Reports.Common;
using HouseholdFarm.Api.Features.Reports.Finance;
using HouseholdFarm.Api.Features.Reports.Production;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HouseholdFarm.Api.Features.Ai;

public sealed class AISeasonSummaryService(
    AppDbContext db,
    IAIClient aiClient,
    IAIUsageService usage,
    ISeasonFinanceService seasonFinance,
    IPreviousSeasonService previousSeasons,
    ICurrentUser currentUser,
    IOptions<AIOptions> options,
    ILogger<AISeasonSummaryService> logger) : IAISeasonSummaryService
{
    public const int ContentMaxLength = 2000;

    private static readonly CultureInfo _vi = CultureInfo.GetCultureInfo("vi-VN");

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task<CreateSeasonSummaryResponse> CreateAsync(CreateSeasonSummaryRequest request, CancellationToken ct)
    {
        EnsureCanUse();
        var season = await FindSeasonAsync(request.SeasonId, ct);

        // BR-AI-05: chỉ tóm tắt mùa vụ đã chốt, vì số liệu mùa vụ đang canh tác còn thay đổi.
        if (season.Status != SeasonStatus.Closed)
        {
            throw new AppException(
                ErrorCodes.SeasonInvalidState,
                "Chỉ tạo được tóm tắt cho mùa vụ đã chốt.",
                new { currentStatus = season.Status });
        }

        await usage.EnsureAvailableAsync(ct);

        var facts = await CollectFactsAsync(season, ct);
        var reply = await aiClient.GenerateAsync(
            new AIRequest(Instruction, [new AIUserTurn(JsonSerializer.Serialize(facts, _json))], []),
            ct);
        if (string.IsNullOrWhiteSpace(reply.Text))
        {
            throw new AppException(
                ErrorCodes.AIUnavailable,
                "AI chưa viết được tóm tắt cho mùa vụ này. Thử lại sau; các chức năng khác vẫn dùng bình thường.");
        }

        var summary = new AISeasonSummary
        {
            SeasonId = season.Id,
            Content = Truncate(reply.Text.Trim()),
            Model = options.Value.Model ?? string.Empty,
        };
        db.AISeasonSummaries.Add(summary);

        // BR-AI-04: tính lượt khi dịch vụ AI đã trả kết quả. Bản tóm tắt và lượt được lưu trong cùng một lần lưu,
        // để không có bản tóm tắt nào đã lưu mà chưa tính lượt.
        var quota = await usage.RecordAsync(AIFeature.SeasonSummary, ct);
        logger.LogInformation("Tạo tóm tắt AI cho mùa vụ {SeasonId}", season.Id);
        return new CreateSeasonSummaryResponse(ToResponse(summary, season.ClosedAt), quota);
    }

    public async Task<SeasonSummaryResponse?> GetLatestAsync(SeasonSummaryQuery query, CancellationToken ct)
    {
        EnsureCanUse();
        var season = await FindSeasonAsync(query.SeasonId, ct);

        // BR-AI-05: tóm tắt chỉ hiển thị khi mùa vụ đang Closed.
        if (season.Status != SeasonStatus.Closed)
        {
            return null;
        }

        var latest = await db.AISeasonSummaries
            .AsNoTracking()
            .Where(s => s.SeasonId == season.Id)
            .OrderByDescending(s => s.CreatedAt)
            .ThenByDescending(s => s.Id)
            .FirstOrDefaultAsync(ct);
        return latest is null ? null : ToResponse(latest, season.ClosedAt);
    }

    // Ma trận phân quyền nhóm AI: Chủ hộ, Thành viên hộ có TC (BR-AI-01, BR-AI-05).
    private void EnsureCanUse()
    {
        currentUser.EnsureNotWorker();
        currentUser.EnsureCanManageFinance();
    }

    // BR-USR-13: quyền TC mở rộng sang mọi mùa vụ của hộ.
    private async Task<Season> FindSeasonAsync(Guid seasonId, CancellationToken ct) =>
        await db.Seasons
            .AsNoTracking()
            .VisibleTo(currentUser, ExtraPermission.ManageFinance)
            .Include(s => s.Plot)
            .Include(s => s.Crop)
            .FirstOrDefaultAsync(s => s.Id == seasonId, ct)
        ?? throw AppException.NotFound("mùa vụ");

    private static SeasonSummaryResponse ToResponse(AISeasonSummary summary, DateTime? closedAt) => new(
        summary.Id,
        summary.SeasonId,
        summary.Content,
        summary.Model,
        summary.CreatedAt,
        closedAt is { } closed && summary.CreatedAt < closed);

    /// <summary>
    /// Số liệu gửi cho AI: chỉ cây trồng, mã thửa, ngày, sản lượng và số liệu tài chính; không có tên người, số điện thoại,
    /// địa chỉ (BR-AI-07, NFR-13).
    /// </summary>
    private async Task<object> CollectFactsAsync(Season season, CancellationToken ct)
    {
        // BR-RPT-11: tóm tắt dùng tiêu chí mặc định "Cùng thửa".
        var previous = await previousSeasons.FindPreviousSeasonAsync(
            season.Id,
            PreviousSeasonCompareBy.SamePlot,
            includeFinanceScope: true,
            ct);

        Guid[] seasonIds = previous is null ? [season.Id] : [season.Id, previous.SeasonId];
        var finance = (await seasonFinance.GetAsync(seasonIds, ct)).ToDictionary(f => f.SeasonId);

        // BR-RPT-01: sản lượng không tính phiếu thu hoạch đã hủy.
        var harvested = await db.HarvestRecords
            .AsNoTracking()
            .Where(h => h.SeasonId == season.Id && h.VoidedAt == null)
            .SumAsync(h => (decimal?)h.Quantity, ct) ?? 0m;

        var unit = ReportLabels.Of(season.Crop.YieldUnit);
        var current = new
        {
            cayTrong = season.Crop.Name,
            maThua = season.Plot.Code,
            dienTichThuaM2 = season.Plot.AreaM2,
            ngayBatDau = Date(season.StartDate),
            donViSanLuong = unit,
            sanLuongMucTieu = season.TargetYield,
            sanLuongThucTe = harvested,
            chenhLechSoVoiMucTieuPhanTram = season.TargetYield > 0m
                ? Math.Round((harvested - season.TargetYield) / season.TargetYield * 100m, 1, MidpointRounding.AwayFromZero)
                : (decimal?)null,
            taiChinh = Finance(finance.GetValueOrDefault(season.Id)),
        };

        object? previousFacts = null;
        if (previous is not null)
        {
            var sameUnit = previous.YieldUnit == season.Crop.YieldUnit;
            previousFacts = new
            {
                cayTrong = previous.CropName,
                maThua = previous.PlotCode,
                ngayBatDau = Date(previous.StartDate),
                donViSanLuong = ReportLabels.Of(previous.YieldUnit),
                sanLuongThucTe = previous.ActualYield,

                // BR-RPT-11: khác đơn vị sản lượng thì không so sánh, hệ thống không quy đổi.
                soSanhSanLuong = sameUnit ? "Cùng đơn vị, so sánh được" : "Khác đơn vị, không so sánh",
                taiChinh = Finance(finance.GetValueOrDefault(previous.SeasonId)),
            };
        }

        return new
        {
            muaVu = current,
            muaTruocCungThua = previousFacts,
            ghiChu = previous is null ? "Chưa có mùa trước để so sánh" : null,
        };
    }

    private static object? Finance(SeasonFinanceResponse? f) => f is null
        ? null
        : new
        {
            chiPhiVatTu = f.SupplyCost,
            chiPhiGhiTay = f.ExpenseAmount,
            tongChiPhi = f.SupplyCost + f.ExpenseAmount,
            doanhThu = f.Revenue,
            daThu = f.PaidAmount,
            congNo = f.OutstandingAmount,
            loiNhuan = f.Profit,
        };

    private static string Date(DateOnly date) => date.ToString("dd/MM/yyyy", _vi);

    // Nội dung quá dài thì lùi về dấu cách gần nhất và thêm "..." để người đọc biết bị cắt (NFR-14).
    private static string Truncate(string content)
    {
        const string Ellipsis = "...";
        if (content.Length <= ContentMaxLength)
        {
            return content;
        }

        var limit = ContentMaxLength - Ellipsis.Length;
        var cut = content.LastIndexOf(' ', limit);
        return (cut > 0 ? content[..cut] : content[..limit]).TrimEnd() + Ellipsis;
    }

    // FR-AI-01: chỉ nêu số liệu và chênh lệch, không suy đoán nguyên nhân (BR-AI-06).
    private const string Instruction = """
        Bạn viết đoạn tóm tắt kết quả một mùa vụ đã chốt của một hộ làm nông nghiệp, dựa duy nhất trên số liệu JSON người dùng gửi.
        Quy tắc:
        1. Chỉ nêu số liệu và chênh lệch: sản lượng so với mục tiêu, chi phí, doanh thu, lợi nhuận, và so với mùa trước cùng thửa nếu có.
        2. Không suy đoán nguyên nhân, không đưa lời khuyên, không chẩn đoán bệnh cây, không dự báo năng suất hay giá cả.
        3. Không bịa số liệu. Trường nào null hoặc không có thì bỏ qua. Không có mùa trước thì ghi "Chưa có mùa trước để so sánh".
        4. Mùa trước khác đơn vị sản lượng thì không so sánh sản lượng, ghi "Khác đơn vị, không so sánh".
        5. Không có phần tài chính thì không nhắc tới chi phí, doanh thu, lợi nhuận.
        6. Viết tiếng Việt, ngắn gọn (không quá 6 câu), văn xuôi thường, không dùng markdown, không tiêu đề, xưng hô trung tính.
           Tiền ghi theo đồng kèm dấu chấm ngăn cách hàng nghìn (ví dụ 1.250.000 ₫), ngày dạng dd/MM/yyyy.
        """;
}
