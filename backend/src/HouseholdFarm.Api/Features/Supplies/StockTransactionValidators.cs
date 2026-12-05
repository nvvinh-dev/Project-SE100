using FluentValidation;
using HouseholdFarm.Api.Common.Time;
using HouseholdFarm.Api.Domain.Enums;

namespace HouseholdFarm.Api.Features.Supplies;

// Validator chỉ kiểm tra định dạng theo từng loại giao dịch; tồn, trạng thái mùa vụ, trạng thái vật tư kiểm tra trong service.
public sealed class CreateStockTransactionRequestValidator : AbstractValidator<CreateStockTransactionRequest>
{
    // Một lần mua ở đại lý hiếm khi quá vài chục món; giới hạn để một yêu cầu không khóa quá nhiều dòng vật tư.
    private const int MaxLines = 50;

    public CreateStockTransactionRequestValidator(IAppClock clock)
    {
        RuleFor(r => r.Type)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Vui lòng chọn loại giao dịch.")
            .IsInEnum().WithMessage("Loại giao dịch không hợp lệ.");
        RuleFor(r => r.TransactionDate)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Vui lòng chọn ngày giao dịch.")
            // BR-GEN-05: "hôm nay" theo giờ Việt Nam.
            .Must(date => date <= clock.Today).WithMessage("Ngày giao dịch không được sau hôm nay.");

        When(r => r.Lines is null, SingleLineRules);
        When(r => r.Lines is not null, MultiLineRules);
    }

    private void SingleLineRules()
    {
        RuleFor(r => r.SupplyId).NotEmpty().WithMessage("Vui lòng chọn vật tư.");
        RuleFor(r => r.RequestId).NotEmpty().WithMessage("Thiếu mã yêu cầu.");

        // Cột numeric(18,3): giá trị lẻ hơn 3 chữ số bị làm tròn, quá lớn thì tràn cột.
        RuleFor(r => r.Quantity).StockQuantityPrecision();

        When(r => r.Type == StockTransactionType.In, () =>
        {
            RuleFor(r => r.Quantity).GreaterThan(0).WithMessage("Số lượng nhập phải lớn hơn 0.");
            RuleFor(r => r.UnitCost).StockInUnitCostRules();
            RuleFor(r => r)
                .Must(r => StockInRuleExtensions.TotalCostFits(r.Quantity, r.UnitCost))
                .OverridePropertyName(nameof(CreateStockTransactionRequest.UnitCost))
                .WithMessage(StockInRuleExtensions.TotalCostTooLarge);
            // BR-SUP-05: nhập kho không tạo chi phí mùa vụ.
            RuleFor(r => r.SeasonId).Null().WithMessage("Nhập kho không gắn với mùa vụ.");
        });

        When(r => r.Type == StockTransactionType.Out, () =>
        {
            // Gửi lên số dương, service lưu thành số âm.
            RuleFor(r => r.Quantity).GreaterThan(0).WithMessage("Số lượng xuất phải lớn hơn 0.");
            // BR-SUP-06: xuất kho bắt buộc gắn mùa vụ.
            RuleFor(r => r.SeasonId).NotNull().WithMessage("Vui lòng chọn mùa vụ.");
        });

        When(r => r.Type == StockTransactionType.Adjustment, () =>
        {
            // BR-SUP-09: có dấu, tăng dương, giảm âm.
            RuleFor(r => r.Quantity).NotEqual(0).WithMessage("Số lượng điều chỉnh phải khác 0.");
            // BR-GEN-06: lý do không rỗng sau khi bỏ khoảng trắng.
            RuleFor(r => r.Reason).NotEmpty().WithMessage("Vui lòng nhập lý do điều chỉnh.");
            RuleFor(r => r.SeasonId).Null().WithMessage("Điều chỉnh tồn không gắn với mùa vụ.");
        });
    }

    // BR-SUP-13: nhập kho nhiều dòng, các trường của một dòng nằm trong từng dòng.
    private void MultiLineRules()
    {
        RuleFor(r => r.Type)
            .Equal(StockTransactionType.In)
            .WithMessage("Chỉ nhập kho mới gửi được nhiều dòng.");
        RuleFor(r => r.SeasonId).Null().WithMessage("Nhập kho không gắn với mùa vụ.");
        RuleFor(r => r)
            .Must(r => r.SupplyId == Guid.Empty && r.Quantity == 0 && r.UnitCost is null && r.Note is null && r.RequestId == Guid.Empty)
            .OverridePropertyName(nameof(CreateStockTransactionRequest.Lines))
            .WithMessage("Khi gửi nhiều dòng thì vật tư, số lượng, đơn giá, ghi chú, mã yêu cầu nằm trong từng dòng.");
        RuleFor(r => r.Lines!)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Vui lòng thêm ít nhất một dòng vật tư.")
            .Must(lines => lines.Count <= MaxLines).WithMessage($"Một lần nhập tối đa {MaxLines} dòng.");
        RuleForEach(r => r.Lines!).SetValidator(new StockInLineRequestValidator());

        // BR-SUP-13: không trùng vật tư trong một lần gửi; lỗi gắn vào dòng lặp lại sau.
        RuleFor(r => r.Lines!).Custom((lines, context) =>
        {
            var seen = new HashSet<Guid>();
            for (var i = 0; i < lines.Count; i++)
            {
                if (lines[i].SupplyId != Guid.Empty && !seen.Add(lines[i].SupplyId))
                {
                    context.AddFailure($"lines[{i}].supplyId", "Vật tư này đã có ở dòng khác. Gộp số lượng vào một dòng.");
                }
            }

            var requestIds = lines.Where(l => l.RequestId != Guid.Empty).Select(l => l.RequestId).ToList();
            if (requestIds.Count != requestIds.Distinct().Count())
            {
                context.AddFailure("lines", "Mỗi dòng phải có mã yêu cầu riêng.");
            }
        });
    }
}

public sealed class StockInLineRequestValidator : AbstractValidator<StockInLineRequest>
{
    public StockInLineRequestValidator()
    {
        RuleFor(l => l.RequestId).NotEmpty().WithMessage("Thiếu mã yêu cầu.");
        RuleFor(l => l.SupplyId).NotEmpty().WithMessage("Vui lòng chọn vật tư.");
        RuleFor(l => l.Quantity)
            .Cascade(CascadeMode.Stop)
            .GreaterThan(0).WithMessage("Số lượng nhập phải lớn hơn 0.")
            .StockQuantityPrecision();
        RuleFor(l => l.UnitCost).StockInUnitCostRules();
        RuleFor(l => l)
            .Must(l => StockInRuleExtensions.TotalCostFits(l.Quantity, l.UnitCost))
            .OverridePropertyName(nameof(StockInLineRequest.UnitCost))
            .WithMessage(StockInRuleExtensions.TotalCostTooLarge);
    }
}

public sealed class VoidStockTransactionRequestValidator : AbstractValidator<VoidStockTransactionRequest>
{
    public VoidStockTransactionRequestValidator()
    {
        // BR-GEN-06: lý do không rỗng sau khi bỏ khoảng trắng.
        RuleFor(r => r.Reason).NotEmpty().WithMessage("Vui lòng nhập lý do hủy.");
    }
}

public sealed class StockTransactionQueryValidator : AbstractValidator<StockTransactionQuery>
{
    public StockTransactionQueryValidator()
    {
        // page, pageSize do PageQueryValidator chung kiểm tra, không kiểm tra lại ở đây.
        RuleFor(q => q.Type).IsInEnum().WithMessage("Loại giao dịch không hợp lệ.");
        RuleFor(q => q.To)
            .Must((query, to) => query.From is null || to is null || query.From <= to)
            .WithMessage("Ngày kết thúc không được trước ngày bắt đầu.");
    }
}

internal static class StockInRuleExtensions
{
    public const string TotalCostTooLarge = "Thành tiền vượt quá mức cho phép.";

    // Cột total_cost numeric(18,2): thành tiền phải còn vừa 16 chữ số phần nguyên.
    private const double MaxTotalCost = 1e16;

    public static bool TotalCostFits(decimal quantity, decimal? unitCost) => (double)quantity * (double)(unitCost ?? 0) < MaxTotalCost;

    // Cột numeric(18,3).
    public static IRuleBuilderOptions<T, decimal> StockQuantityPrecision<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.PrecisionScale(18, 3, ignoreTrailingZeros: true)
            .WithMessage("Số lượng tối đa 3 chữ số sau dấu phẩy và 15 chữ số phần nguyên.");

    // Cột numeric(18,4).
    public static void StockInUnitCostRules<T>(this IRuleBuilderInitial<T, decimal?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Vui lòng nhập đơn giá nhập.")
            .GreaterThanOrEqualTo(0).WithMessage("Đơn giá nhập không được âm.")
            .PrecisionScale(18, 4, ignoreTrailingZeros: true)
            .WithMessage("Đơn giá tối đa 4 chữ số sau dấu phẩy và 14 chữ số phần nguyên.");
}
