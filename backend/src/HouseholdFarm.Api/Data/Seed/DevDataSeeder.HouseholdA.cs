using HouseholdFarm.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using HouseholdFarm.Api.Features.Crops;
using HouseholdFarm.Api.Features.Expenses;
using HouseholdFarm.Api.Features.FarmTasks;
using HouseholdFarm.Api.Features.Harvests;
using HouseholdFarm.Api.Features.Plots;
using HouseholdFarm.Api.Features.Sales;
using HouseholdFarm.Api.Features.Seasons;
using HouseholdFarm.Api.Features.Supplies;

namespace HouseholdFarm.Api.Data.Seed;

public sealed partial class DevDataSeeder
{
    /// <summary>
    /// Dữ liệu nghiệp vụ của hộ A, đủ tình huống cho demo và cho trợ lý AI. Ngày tính lùi, tới từ hôm nay (giờ Việt Nam) nên
    /// chạy ngày nào cũng có việc trễ hạn, việc hôm nay, mùa vụ đang canh tác:
    /// <list type="bullet">
    /// <item>TD001 trồng lúa ST25 ba vụ liền: hai vụ đã chốt (so sánh mùa trước, biểu đồ) và vụ đang canh tác.</item>
    /// <item>TD002: vụ dưa leo đã hủy, vụ ớt lên kế hoạch có vật tư dự kiến.</item>
    /// <item>TD004: vụ dưa leo đang canh tác, đã thu nhiều lần, còn tồn nông sản.</item>
    /// <item>TD003 ngừng sử dụng.</item>
    /// </list>
    /// Thao tác ghi theo đúng thứ tự thời gian để giá vốn bình quân và tồn tại từng thời điểm hợp lý.
    /// </summary>
    private async Task SeedHouseholdAAsync(HouseholdUsers users, CancellationToken ct)
    {
        var today = clock.Today;
        DateOnly Day(int offset) => today.AddDays(offset);

        var plots = Service<IPlotService>();
        var crops = Service<ICropService>();
        var seasons = Service<ISeasonService>();
        var assignments = Service<ISeasonAssignmentService>();
        var notes = Service<ISeasonNoteService>();
        var supplyPlans = Service<ISeasonSupplyPlanService>();
        var farmTasks = Service<IFarmTaskService>();
        var supplies = Service<ISupplyService>();
        var stock = Service<IStockTransactionService>();
        var harvests = Service<IHarvestService>();
        var adjustments = Service<IProduceStockAdjustmentService>();
        var customers = Service<ICustomerService>();
        var sales = Service<ISaleService>();
        var payments = Service<IPaymentService>();
        var expenses = Service<IExpenseService>();

        await SignInAsync(users.Owner, ct);

        // Danh mục.
        var td001 = await CallAsync(
            new CreatePlotRequest("TD001", 2000m, "Ruộng trước nhà", SoilType.Alluvial, null, WaterSource.RiverCanal, null, null),
            plots.CreateAsync, ct);
        var td002 = await CallAsync(
            new CreatePlotRequest("TD002", 1500m, "Ruộng sau nhà", SoilType.Loam, null, WaterSource.Well, null, null),
            plots.CreateAsync, ct);
        var td003 = await CallAsync(
            new CreatePlotRequest("TD003", 800m, "Vườn cạnh ao", SoilType.Clay, null, WaterSource.PondLake, null, "Đất trũng, hay ngập mùa mưa"),
            plots.CreateAsync, ct);
        await CallAsync(
            new UpdatePlotRequest(
                td003.Code, 800m, td003.LocationDescription, SoilType.Clay, null, WaterSource.PondLake, null,
                RecordStatus.Inactive, "Đất trũng, hay ngập mùa mưa; tạm bỏ không canh tác", td003.Version!.Value),
            (r, c) => plots.UpdateAsync(td003.Id, r, c), ct);
        var td004 = await CallAsync(
            new CreatePlotRequest("TD004", 600m, "Vườn rau cạnh nhà", SoilType.Loam, null, WaterSource.Well, null, null),
            plots.CreateAsync, ct);

        var rice = await CallAsync(
            new CreateCropRequest("Lúa ST25", CropGroup.Staple, null, Unit.Kilogram, "Thời gian sinh trưởng khoảng 95 - 105 ngày"),
            crops.CreateAsync, ct);
        var cucumber = await CallAsync(
            new CreateCropRequest("Dưa leo", CropGroup.Vegetable, null, Unit.Kilogram, "Thu hoạch sau khoảng 35 - 40 ngày gieo"),
            crops.CreateAsync, ct);
        var chili = await CallAsync(
            new CreateCropRequest("Ớt chỉ thiên", CropGroup.Vegetable, null, Unit.Kilogram, null),
            crops.CreateAsync, ct);

        var riceSeed = await NewSupplyAsync("Lúa giống ST25", SupplyGroup.Seed, Unit.Kilogram, 20m, 25000m);
        var npk = await NewSupplyAsync("Phân NPK 16-16-8", SupplyGroup.Fertilizer, Unit.Kilogram, 50m, 15000m);
        var urea = await NewSupplyAsync("Phân Urê", SupplyGroup.Fertilizer, Unit.Kilogram, 30m, 12000m);
        var pesticide = await NewSupplyAsync("Thuốc trừ rầy", SupplyGroup.Pesticide, Unit.Bottle, 5m, 85000m);
        var cucumberSeed = await NewSupplyAsync("Hạt giống dưa leo", SupplyGroup.Seed, Unit.Pack, 2m, 30000m);

        var trader = await CallAsync(
            new CreateCustomerRequest("Thương lái Mẫu Một", "0900000091", "Thu mua lúa tại ruộng", RecordStatus.Active),
            customers.CreateAsync, ct);
        var retailer = await CallAsync(
            new CreateCustomerRequest("Chị Mẫu Hai", "0900000092", "Bán rau ở chợ xã", RecordStatus.Active),
            customers.CreateAsync, ct);

        // Vụ lúa thứ nhất trên TD001, đã chốt: mọi đơn bán đã thu đủ.
        await StockInAsync(riceSeed, 100m, 22000m, -335);
        await StockInAsync(npk, 300m, 14000m, -335);
        await StockInAsync(urea, 200m, 11000m, -335);
        await StockInAsync(pesticide, 10m, 80000m, -335);

        var rice1 = await NewSeasonAsync(td001.Id, rice.Id, -330, -240, 1300m);
        await seasons.StartAsync(rice1, ct);
        await DoneTaskAsync(rice1, FarmTaskType.LandPreparation, -332, 240, users.Owner.Id, null);
        await DoneTaskAsync(rice1, FarmTaskType.Sowing, -330, 180, users.Owner.Id, null, (riceSeed, 80m));
        await DoneTaskAsync(rice1, FarmTaskType.Fertilizing, -300, 120, users.Owner.Id, null, (npk, 100m));
        await StockOutAsync(urea, 50m, rice1, -290, "Bón thúc đẻ nhánh");
        await DoneTaskAsync(rice1, FarmTaskType.Spraying, -280, 90, users.Owner.Id, "Rầy nâu xuất hiện ở góc ruộng giáp mương", (pesticide, 3m));
        // Việc làm cỏ chưa làm: chốt mùa vụ có xác nhận sẽ chuyển thành Đã hủy (BR-SEA-05).
        await NewTaskAsync(rice1, FarmTaskType.Weeding, -270, users.Owner.Id);
        await ExpenseAsync(rice1, ExpenseCategory.Labor, 1500000m, -330, "Thuê người cấy");
        await ExpenseAsync(rice1, ExpenseCategory.Utilities, 300000m, -300, "Tiền điện bơm nước");
        var rice1G1 = await HarvestAsync(rice1, QualityGrade.Grade1, 900m, -238);
        await HarvestAsync(rice1, QualityGrade.Grade2, 350m, -238);
        await ExpenseAsync(rice1, ExpenseCategory.Transport, 400000m, -236, "Chở lúa ra đầu đường");
        await SaleAsync(rice1, trader.Id, null, QualityGrade.Grade1, 900m, 9500m, -235, paid: [(8550000m, -235)], [rice1G1]);
        await SaleAsync(rice1, null, SalesChannel.WholesaleMarket, QualityGrade.Grade2, 330m, 7500m, -234, paid: [(2475000m, -234)]);
        await AdjustProduceAsync(rice1, QualityGrade.Grade2, 20m, -233, ProduceAdjustmentReason.HouseholdUse);
        await CallAsync(
            new CreateSeasonNoteRequest(rice1, "Rầy nâu xuất hiện khoảng ngày thứ 50, phun sớm nên thiệt hại ít. Vụ sau nên thăm đồng kỹ từ tuần thứ 6."),
            notes.CreateAsync, ct);
        await seasons.CloseAsync(rice1, new CloseSeasonRequest(Confirmed: true), ct);
        await BackdateSeasonAsync(rice1, startedDay: -330, closedDay: -232);

        // Vụ lúa thứ hai trên TD001, đã chốt: còn công nợ, có lần thu tiền sau khi chốt.
        await StockInAsync(riceSeed, 100m, 24000m, -205);
        await StockInAsync(npk, 200m, 15000m, -205);

        var rice2 = await NewSeasonAsync(td001.Id, rice.Id, -200, -110, 1300m);
        await seasons.StartAsync(rice2, ct);
        await DoneTaskAsync(rice2, FarmTaskType.LandPreparation, -202, 240, users.Owner.Id, null);
        await DoneTaskAsync(rice2, FarmTaskType.Sowing, -200, 180, users.Owner.Id, null, (riceSeed, 80m));
        await DoneTaskAsync(rice2, FarmTaskType.Fertilizing, -170, 120, users.Owner.Id, null, (npk, 120m));
        await StockOutAsync(urea, 60m, rice2, -160, "Bón thúc đẻ nhánh");
        await DoneTaskAsync(rice2, FarmTaskType.Spraying, -150, 150, users.Owner.Id, "Rầy nhiều hơn vụ trước, phun hai lượt", (pesticide, 4m));
        await DoneTaskAsync(rice2, FarmTaskType.Weeding, -140, 300, users.Owner.Id, null);
        await ExpenseAsync(rice2, ExpenseCategory.Labor, 1600000m, -200, "Thuê người cấy");
        await ExpenseAsync(rice2, ExpenseCategory.Utilities, 350000m, -170, "Tiền điện bơm nước");
        var rice2G1First = await HarvestAsync(rice2, QualityGrade.Grade1, 600m, -110);
        var rice2G1Second = await HarvestAsync(rice2, QualityGrade.Grade1, 400m, -107);
        await HarvestAsync(rice2, QualityGrade.Grade2, 300m, -107);
        await HarvestAsync(rice2, QualityGrade.Grade3, 80m, -107);
        await ExpenseAsync(rice2, ExpenseCategory.Transport, 450000m, -106, "Chở lúa ra đầu đường");
        var rice2Debt = await SaleAsync(
            rice2, trader.Id, null, QualityGrade.Grade1, 1000m, 9800m, -105, paid: [(4000000m, -105)], [rice2G1First, rice2G1Second]);
        await SaleAsync(rice2, retailer.Id, null, QualityGrade.Grade2, 280m, 7800m, -104, paid: []);
        await SaleAsync(rice2, null, SalesChannel.Trader, QualityGrade.Grade3, 50m, 5000m, -104, paid: [(250000m, -104)]);
        await AdjustProduceAsync(rice2, QualityGrade.Grade2, 20m, -103, ProduceAdjustmentReason.KeptForSeed);
        await AdjustProduceAsync(rice2, QualityGrade.Grade3, 30m, -103, ProduceAdjustmentReason.Damaged, "Lúa bị ẩm mốc khi phơi");
        await CallAsync(
            new CreateSeasonNoteRequest(rice2, "Năng suất cao hơn vụ trước nhờ bón thêm NPK; thương lái còn nợ một phần tiền lúa loại 1."),
            notes.CreateAsync, ct);
        await seasons.CloseAsync(rice2, new CloseSeasonRequest(Confirmed: true), ct);
        await BackdateSeasonAsync(rice2, startedDay: -200, closedDay: -102);
        // BR-SAL-06: mùa vụ đã chốt vẫn ghi được thanh toán.
        await PaymentAsync(rice2Debt, 2000000m, -60);

        // Kiểm kê kho sau hai vụ.
        await CallAsync(
            new CreateStockTransactionRequest(
                StockTransactionType.Adjustment, urea, -5m, null, Day(-100), null, "Kiểm kê: bao rách, hao hụt", null, Guid.CreateVersion7()),
            stock.CreateAsync, ct);

        // Chi phí chung của hộ, không gắn mùa vụ; một khoản ghi trùng đã hủy.
        await ExpenseAsync(null, ExpenseCategory.Utilities, 250000m, -60, "Tiền điện giếng khoan tháng trước");
        var duplicate = await ExpenseAsync(null, ExpenseCategory.Utilities, 250000m, -60, "Tiền điện giếng khoan tháng trước");
        await CallAsync(new VoidExpenseRequest("Ghi trùng khoản tiền điện"), (r, c) => expenses.VoidAsync(duplicate, r, c), ct);
        await ExpenseAsync(null, ExpenseCategory.Other, 600000m, -20, "Mua cọc, dây làm giàn", categoryOther: "Dụng cụ làm vườn");

        // Vụ dưa leo trên TD004, đang canh tác: đã thu nhiều lần, còn tồn, có đơn chưa thu và thu một phần.
        await StockInAsync(cucumberSeed, 10m, 30000m, -52);
        var cucumber1 = await NewSeasonAsync(td004.Id, cucumber.Id, -50, 10, 600m);
        await seasons.StartAsync(cucumber1, ct);
        await BackdateSeasonAsync(cucumber1, startedDay: -50);
        await Assign(cucumber1, users.FullMember.Id);
        await Assign(cucumber1, users.Worker.Id);
        await DoneTaskAsync(cucumber1, FarmTaskType.Sowing, -50, 120, users.Owner.Id, null, (cucumberSeed, 4m));
        await DoneTaskAsync(cucumber1, FarmTaskType.Fertilizing, -35, 60, users.Owner.Id, null, (npk, 30m));
        await ExpenseAsync(cucumber1, ExpenseCategory.Labor, 500000m, -35, "Thuê người làm giàn");
        await HarvestAsync(cucumber1, QualityGrade.Grade1, 150m, -12);
        await HarvestAsync(cucumber1, QualityGrade.Grade2, 40m, -12);
        await HarvestAsync(cucumber1, QualityGrade.Grade1, 180m, -5);
        await HarvestAsync(cucumber1, QualityGrade.Grade2, 50m, -5);
        await HarvestAsync(cucumber1, QualityGrade.Grade3, 20m, -5);
        await SaleAsync(
            cucumber1, retailer.Id, null, QualityGrade.Grade1, 250m, 12000m, -4, paid: [(1000000m, -4)]);
        await SaleAsync(cucumber1, null, SalesChannel.Online, QualityGrade.Grade2, 60m, 8000m, -3, paid: []);
        await AdjustProduceAsync(cucumber1, QualityGrade.Grade3, 10m, -3, ProduceAdjustmentReason.Damaged, "Trái bị dập khi chở");
        await NewTaskAsync(cucumber1, FarmTaskType.Watering, 0, users.Worker.Id);

        // Vụ lúa thứ ba trên TD001, đang canh tác: đủ trạng thái công việc, có nhóm việc lặp, vật tư dưới ngưỡng.
        await StockInAsync(riceSeed, 50m, 25000m, -50);
        await StockInAsync(npk, 100m, 15500m, -50);
        await StockInAsync(pesticide, 1m, 85000m, -50);

        var rice3 = await NewSeasonAsync(td001.Id, rice.Id, -45, 45, 1350m);
        await seasons.StartAsync(rice3, ct);
        await BackdateSeasonAsync(rice3, startedDay: -45);
        await Assign(rice3, users.Member.Id);
        await Assign(rice3, users.Worker.Id);
        await ExpenseAsync(rice3, ExpenseCategory.Labor, 1700000m, -42, "Thuê người cấy");
        await DoneTaskAsync(rice3, FarmTaskType.LandPreparation, -44, 240, users.Worker.Id, null);
        await DoneTaskAsync(rice3, FarmTaskType.Sowing, -42, 180, users.Owner.Id, null, (riceSeed, 45m));
        await DoneTaskAsync(rice3, FarmTaskType.Fertilizing, -20, 90, users.Member.Id, null, (npk, 100m));
        await StockOutAsync(urea, 40m, rice3, -15, "Bón thúc đẻ nhánh");

        // Nhân công báo xong việc bón phân: Nhân công không ghi vật tư nên việc còn dòng vật tư chưa ghi lượng thực dùng (BR-TSK-13).
        var workerFertilizing = await NewTaskAsync(rice3, FarmTaskType.Fertilizing, -30, users.Worker.Id, (urea, 30m));
        await SignInAsync(users.Worker, ct);
        // Nhân công được giao phải nhận việc trước khi tự báo xong (BR-TSK-16).
        await farmTasks.AcceptAsync(workerFertilizing.Id, ct);
        await RecordAsync(workerFertilizing, FarmTaskStatus.Done, -30, 60, fieldNote: "Đã rải hết phân theo hàng");
        await SignInAsync(users.Owner, ct);

        // Thuốc trong kho không đủ cho lần phun: việc chờ bổ sung vật tư.
        var spraying = await NewTaskAsync(rice3, FarmTaskType.Spraying, -8, users.Owner.Id, (pesticide, 6m));
        await RecordAsync(spraying, FarmTaskStatus.WaitingForSupply, performedDay: null, minutes: null, fieldNote: "Trong kho chỉ còn 4 chai, cần mua thêm");

        // Tưới định kỳ 7 ngày một lần đến hết mùa vụ: lần đầu đã xong, lần thứ hai trễ hạn, có lần đúng hôm nay.
        var watering = await CallAsync(
            new CreateFarmTaskRequest(rice3, FarmTaskType.Watering, null, Day(-14), users.Worker.Id, 60, "Giữ mực nước 3 - 5 cm", null, 7),
            farmTasks.CreateRecurringAsync, ct);
        await RecordAsync(watering[0], FarmTaskStatus.Done, -14, 60);

        await NewTaskAsync(rice3, FarmTaskType.PestInspection, -3, users.Worker.Id);
        await NewTaskAsync(rice3, FarmTaskType.Weeding, 2, users.Member.Id);
        await NewTaskAsync(rice3, FarmTaskType.Fertilizing, 10, users.Member.Id, (npk, 50m), (urea, 30m));
        await NewTaskCoreAsync(rice3, FarmTaskType.Other, 20, null, "Dặm lúa chỗ chết", []);

        // Vụ dưa leo trên TD002 bị hủy khi còn lên kế hoạch.
        var cancelled = await NewSeasonAsync(td002.Id, cucumber.Id, -90, -40, 700m);
        await seasons.CancelAsync(cancelled, new CancelSeasonRequest("Mưa lớn kéo dài, ruộng ngập không xuống giống được", Confirmed: true), ct);
        await BackdateSeasonAsync(cancelled, cancelledDay: -92);

        // Vụ ớt trên TD002 lên kế hoạch, có vật tư dự kiến và việc làm đất.
        var chili1 = await NewSeasonAsync(td002.Id, chili.Id, 15, 105, 900m);
        await Assign(chili1, users.FullMember.Id);
        await CallAsync(new CreateSeasonSupplyPlanRequest(chili1, npk, 80m), supplyPlans.CreateAsync, ct);
        await CallAsync(new CreateSeasonSupplyPlanRequest(chili1, urea, 40m), supplyPlans.CreateAsync, ct);
        await NewTaskAsync(chili1, FarmTaskType.LandPreparation, 15, users.FullMember.Id);

        return;

        async Task<Guid> NewSupplyAsync(string name, SupplyGroup group, Unit unit, decimal minStock, decimal referencePrice) =>
            (await CallAsync(
                new CreateSupplyRequest(null, name, group, unit, minStock, referencePrice, null), supplies.CreateAsync, ct)).Id;

        Task<StockTransactionResponse> StockInAsync(Guid supplyId, decimal quantity, decimal unitCost, int day) => CallAsync(
            new CreateStockTransactionRequest(
                StockTransactionType.In, supplyId, quantity, unitCost, Day(day), null, null, null, Guid.CreateVersion7()),
            stock.CreateAsync, ct);

        Task<StockTransactionResponse> StockOutAsync(Guid supplyId, decimal quantity, Guid seasonId, int day, string note) => CallAsync(
            new CreateStockTransactionRequest(
                StockTransactionType.Out, supplyId, quantity, null, Day(day), seasonId, null, note, Guid.CreateVersion7()),
            stock.CreateAsync, ct);

        async Task<Guid> NewSeasonAsync(Guid plotId, Guid cropId, int startDay, int harvestDay, decimal targetYield) =>
            (await CallAsync(
                new CreateSeasonRequest(plotId, cropId, Day(startDay), Day(harvestDay), targetYield), seasons.CreateAsync, ct)).Id;

        // Service ghi thời điểm bắt đầu, chốt, hủy là lúc chạy seed; báo cáo lọc mùa vụ theo closed_at, cancelled_at (BR-RPT-13)
        // nên phải lùi về đúng ngày của từng vụ, nếu không mọi vụ cũ đều rơi vào kỳ báo cáo hiện tại.
        Task BackdateSeasonAsync(Guid seasonId, int? startedDay = null, int? closedDay = null, int? cancelledDay = null)
        {
            DateTime? At(int? day) => day is { } d ? clock.StartOfDayUtc(Day(d)).AddHours(10) : null;
            var startedAt = At(startedDay);
            var closedAt = At(closedDay);
            var cancelledAt = At(cancelledDay);
            return db.Seasons
                .Where(s => s.Id == seasonId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.StartedAt, x => startedAt ?? x.StartedAt)
                    .SetProperty(x => x.ClosedAt, x => closedAt ?? x.ClosedAt)
                    .SetProperty(x => x.CancelledAt, x => cancelledAt ?? x.CancelledAt), ct);
        }

        Task<SeasonAssignmentResponse> Assign(Guid seasonId, Guid userId) =>
            CallAsync(new CreateSeasonAssignmentRequest(seasonId, userId), assignments.AssignAsync, ct);

        Task<FarmTaskResponse> NewTaskAsync(
            Guid seasonId,
            FarmTaskType type,
            int day,
            Guid? assigneeId,
            params (Guid SupplyId, decimal Quantity)[] planned) =>
            NewTaskCoreAsync(seasonId, type, day, assigneeId, null, planned);

        Task<FarmTaskResponse> NewTaskCoreAsync(
            Guid seasonId,
            FarmTaskType type,
            int day,
            Guid? assigneeId,
            string? typeOther,
            (Guid SupplyId, decimal Quantity)[] planned) => CallAsync(
            new CreateFarmTaskRequest(
                seasonId, type, typeOther, Day(day), assigneeId, null, null,
                planned.Length == 0 ? null : planned.Select(p => new FarmTaskPlannedSupplyInput(p.SupplyId, p.Quantity)).ToList()),
            farmTasks.CreateAsync, ct);

        // Chủ hộ ghi kết quả, kể cả việc giao cho người khác.
        async Task DoneTaskAsync(
            Guid seasonId,
            FarmTaskType type,
            int day,
            int minutes,
            Guid? assigneeId,
            string? abnormalNote,
            params (Guid SupplyId, decimal Quantity)[] supplies)
        {
            var task = await NewTaskCoreAsync(seasonId, type, day, assigneeId, null, supplies);
            // Ghi lượng thực dùng sinh giao dịch xuất kho gắn mùa vụ (BR-TSK-08), như khi người dùng ghi kết quả.
            await RecordAsync(task, FarmTaskStatus.Done, day, minutes, abnormalNote, actual: supplies);
        }

        Task<object> RecordAsync(
            FarmTaskResponse task,
            FarmTaskStatus status,
            int? performedDay,
            int? minutes,
            string? abnormalNote = null,
            string? fieldNote = null,
            (Guid SupplyId, decimal Quantity)[]? actual = null) => CallAsync(
            new RecordFarmTaskResultRequest(
                status,
                performedDay is { } d ? Day(d) : null,
                minutes,
                abnormalNote,
                fieldNote,
                actual is { Length: > 0 } ? actual.Select(a => new FarmTaskActualSupplyInput(a.SupplyId, a.Quantity)).ToList() : null,
                null,
                task.Version),
            (r, c) => farmTasks.RecordResultAsync(task.Id, r, c), ct);

        async Task<Guid> HarvestAsync(Guid seasonId, QualityGrade grade, decimal quantity, int day) =>
            (await CallAsync(
                new CreateHarvestRecordRequest(Guid.CreateVersion7(), seasonId, Day(day), grade, quantity, null),
                harvests.CreateAsync, ct)).Id;

        Task<ProduceStockAdjustmentResponse> AdjustProduceAsync(
            Guid seasonId,
            QualityGrade grade,
            decimal quantity,
            int day,
            ProduceAdjustmentReason reason,
            string? note = null) => CallAsync(
            new CreateProduceStockAdjustmentRequest(Guid.CreateVersion7(), seasonId, grade, quantity, Day(day), reason, null, note),
            adjustments.CreateAsync, ct);

        async Task<Guid> SaleAsync(
            Guid seasonId,
            Guid? customerId,
            SalesChannel? channel,
            QualityGrade grade,
            decimal quantity,
            decimal unitPrice,
            int day,
            (decimal Amount, int Day)[] paid,
            IReadOnlyList<Guid>? harvestRecordIds = null)
        {
            var sale = await CallAsync(
                new CreateSaleRequest(
                    Guid.CreateVersion7(), seasonId, customerId, channel, null, grade, quantity, unitPrice, Day(day), null, harvestRecordIds),
                sales.CreateAsync, ct);
            foreach (var (amount, paymentDay) in paid)
            {
                await PaymentAsync(sale.Id, amount, paymentDay);
            }

            return sale.Id;
        }

        Task<PaymentResponse> PaymentAsync(Guid saleId, decimal amount, int day) => CallAsync(
            new CreatePaymentRequest(Guid.CreateVersion7(), saleId, amount, Day(day), null),
            payments.CreateAsync, ct);

        async Task<Guid> ExpenseAsync(
            Guid? seasonId,
            ExpenseCategory category,
            decimal amount,
            int day,
            string note,
            string? categoryOther = null) =>
            (await CallAsync(
                new CreateExpenseRequest(Guid.CreateVersion7(), seasonId, category, categoryOther, amount, Day(day), note),
                expenses.CreateAsync, ct)).Id;
    }
}
