using Entities = HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Common.LookupCodes;

/// <summary>Tiền tố mã tra cứu theo đối tượng (glossary mục 10). Không lưu thành cột, là phần đầu của <c>code</c>.</summary>
public static class LookupCodePrefix
{
    public const string Crop = "CT";
    public const string Season = "MV";
    public const string FarmTask = "CV";
    public const string HarvestRecord = "TH";
    public const string StockIn = "NK";
    public const string StockOut = "XK";
    public const string StockAdjustment = "DC";
    public const string Sale = "BH";
    public const string Payment = "TT";
    public const string Expense = "CP";
    public const string Customer = "KH";
    public const string HouseholdUser = "TV";

    /// <summary>
    /// Tiền tố của bản ghi, hoặc <c>null</c> khi bản ghi không có mã tra cứu (thửa, vật tư, hộ, tài khoản Owner, SystemAdmin...).
    /// </summary>
    // Mẫu kiểu ghi đủ Entities.X: tên hằng trùng tên entity, viết tắt sẽ thành so sánh với hằng chuỗi.
    public static string? For(object entity) => entity switch
    {
        Entities.Crop => Crop,
        Entities.Season => Season,
        Entities.FarmTask => FarmTask,
        Entities.HarvestRecord => HarvestRecord,
        // Giao dịch xuất sinh từ công việc cũng là Out nên dùng XK như xuất thủ công.
        Entities.StockTransaction { Type: StockTransactionType.In } => StockIn,
        Entities.StockTransaction { Type: StockTransactionType.Out } => StockOut,
        Entities.StockTransaction { Type: StockTransactionType.Adjustment } => StockAdjustment,
        Entities.Sale => Sale,
        // Thanh toán đầu tạo cùng giao dịch bán cũng là một Payment nên có mã TT riêng.
        Entities.Payment => Payment,
        Entities.Expense => Expense,
        Entities.Customer => Customer,
        Entities.ApplicationUser { Role: UserRole.Member or UserRole.Worker } => HouseholdUser,
        _ => null,
    };
}
