using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Responses;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.FarmTasks;
using HouseholdFarm.Api.Tests.Features.Supplies;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace HouseholdFarm.Api.Tests.Features.FarmTasks;

/// <summary>
/// Kiểm thử ghi kết quả công việc, xuất kho vật tư, thiếu vật tư, bổ sung kết quả và chế độ Nhân công
/// (FR-TSK-04..07, FR-TSK-10, BR-TSK-05..10, BR-USR-14, TC-03, TC-04, TC-20).
/// </summary>
public class FarmTaskRecordResultTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string TasksPath = "/api/farm-tasks";

    [Fact(DisplayName = "FR-TSK-04, FR-TSK-05, TC-04: Ghi kết quả Hoàn thành xuất kho vật tư và cảnh báo LOW_STOCK (thành viên không cần quyền Kho)")]
    public async Task RecordResult_DoneWithSupply_StocksOutAndWarnsLowStock()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Member, ct);

        // TC-04: Tồn 100 kg, ngưỡng tối thiểu 30 kg
        var supply = await SupplyTestData.CreateSupplyAsync(
            factory.Postgres, household, "VT001", ct, name: "NPK 16-16-8", minStockLevel: 30m);
        await SupplyTestData.CreateTransactionAsync(
            factory.Postgres, household, supply, StockTransactionType.In, 100m, ct, unitCost: 20_000m);

        var task = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 10, 10), ct,
            assignee: household.Member,
            createdBy: household.Owner,
            supplies: (supply, 80m, null, null));

        // Thành viên (không có CanManageStock) ghi kết quả dùng 80 kg cho việc giao cho mình
        var memberClient = factory.CreateClientFor(household.Member);
        var performedDate = new DateOnly(2026, 10, 11);
        var request = new RecordFarmTaskResultRequest(
            FarmTaskStatus.Done,
            performedDate,
            75,
            "Lá hơi vàng nhẹ",
            "Nắng ráo buổi sáng",
            [new FarmTaskActualSupplyInput(supply.Id, 80m)],
            null,
            task.Version);

        var response = await memberClient.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            request,
            FarmTaskTestData.JsonOptions,
            ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.ReadJsonAsync(ct);
        var data = json.GetProperty("data");
        Assert.Equal("Done", data.GetProperty("status").GetString());
        Assert.Equal("2026-10-11", data.GetProperty("performedDate").GetString());
        Assert.Equal(75, data.GetProperty("actualDurationMinutes").GetInt32());
        Assert.NotEqual(System.Text.Json.JsonValueKind.Null, data.GetProperty("completedAt").ValueKind);

        var usageItem = data.GetProperty("supplyUsages")[0];
        Assert.Equal(80m, usageItem.GetProperty("actualQuantity").GetDecimal());
        Assert.Equal(20m, usageItem.GetProperty("currentStock").GetDecimal());
        var stockTxId = usageItem.GetProperty("stockTransactionId").GetGuid();

        var warnings = json.GetProperty("warnings").EnumerateArray().ToList();
        Assert.Contains(warnings, w => w.GetProperty("code").GetString() == WarningCodes.LowStock);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var tx = await db.StockTransactions.SingleAsync(t => t.Id == stockTxId, ct);
        Assert.Equal(StockTransactionType.Out, tx.Type);
        Assert.Equal(-80m, tx.Quantity);
        Assert.Equal(season.Id, tx.SeasonId);
        Assert.Equal(performedDate, tx.TransactionDate);
        Assert.NotEqual(Guid.Empty, tx.RequestId);
    }

    [Fact(DisplayName = "TC-03, BR-TSK-09, FR-TSK-06: Thiếu tồn kho rollback toàn bộ; cho phép chuyển WaitingForSupply hoặc âm kho khi hộ bật")]
    public async Task RecordResult_InsufficientStock_RollsBackAndSupportsWaitingOrNegativeStock()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        // TC-03: tồn 5 kg, hộ không bật âm kho
        var supply = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);
        await SupplyTestData.CreateTransactionAsync(
            factory.Postgres, household, supply, StockTransactionType.In, 5m, ct, unitCost: 10_000m);

        var task = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 10, 10), ct,
            supplies: (supply, 8m, null, null));

        var ownerClient = factory.CreateClientFor(household.Owner);
        var insufficientReq = new RecordFarmTaskResultRequest(
            FarmTaskStatus.Done,
            new DateOnly(2026, 10, 10),
            60,
            "Thiếu phân",
            null,
            [new FarmTaskActualSupplyInput(supply.Id, 8m)],
            null,
            task.Version);

        var insufficientRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            insufficientReq,
            FarmTaskTestData.JsonOptions,
            ct);
        var problem = await insufficientRes.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.InsufficientStock, ct);
        var details = problem.GetProperty("details");
        Assert.Equal(supply.Id, details.GetProperty("supplyId").GetGuid());
        Assert.Equal(5m, details.GetProperty("available").GetDecimal());
        Assert.Equal(8m, details.GetProperty("requested").GetDecimal());

        // Kiểm tra DB không có gì thay đổi sau khi rollback
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            var reloaded = await db.FarmTasks.Include(t => t.SupplyUsages).SingleAsync(t => t.Id == task.Id, ct);
            Assert.Equal(FarmTaskStatus.Pending, reloaded.Status);
            Assert.Null(reloaded.PerformedDate);
            Assert.Null(reloaded.SupplyUsages[0].StockTransactionId);
            Assert.Equal(1, await db.StockTransactions.CountAsync(t => t.SupplyId == supply.Id, ct));
        }

        // Lựa chọn (1): chuyển công việc sang Chờ bổ sung vật tư
        var waitingRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.WaitingForSupply,
                null,
                null,
                null,
                "Chờ nhập thêm phân",
                [new FarmTaskActualSupplyInput(supply.Id, null)],
                null,
                task.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, waitingRes.StatusCode);
        var waitingData = (await waitingRes.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal("WaitingForSupply", waitingData.GetProperty("status").GetString());
        var waitingVersion = waitingData.GetProperty("version").GetUInt32();

        // Bật âm kho -> ghi dùng 8 kg thành công với cảnh báo NEGATIVE_STOCK, tồn còn -3 kg
        await SupplyTestData.SetAllowNegativeStockAsync(factory.Postgres, household, true, ct);
        var negativeRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            insufficientReq with { Version = waitingVersion },
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, negativeRes.StatusCode);
        var negativeJson = await negativeRes.ReadJsonAsync(ct);
        Assert.Equal(-3m, negativeJson.GetProperty("data").GetProperty("supplyUsages")[0].GetProperty("currentStock").GetDecimal());
        var warnings = negativeJson.GetProperty("warnings").EnumerateArray().ToList();
        Assert.Contains(warnings, w => w.GetProperty("code").GetString() == WarningCodes.NegativeStock);
    }

    [Fact(DisplayName = "FR-TSK-07, BR-TSK-08, BR-TSK-10: Bổ sung sau hoàn thành, chống xuất trùng, sửa/bỏ vật tư bắt buộc lý do và Void giao dịch cũ")]
    public async Task RecordResult_SupplementAfterDone_VoidAndReissueSuppliesAndPreserveStockTxDate()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        var supplyA = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);
        var supplyB = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT002", ct);
        await SupplyTestData.CreateTransactionAsync(factory.Postgres, household, supplyA, StockTransactionType.In, 50m, ct, unitCost: 10_000m);
        await SupplyTestData.CreateTransactionAsync(factory.Postgres, household, supplyB, StockTransactionType.In, 50m, ct, unitCost: 20_000m);

        var task = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 10, 10), ct,
            supplies: (supplyA, 10m, null, null));

        var ownerClient = factory.CreateClientFor(household.Owner);

        // Bước 1: Hoàn thành dùng 10 kg supplyA và thêm 5 kg supplyB (không nằm trong dự kiến)
        var initialDate = new DateOnly(2026, 10, 11);
        var step1Res = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done,
                initialDate,
                60,
                null,
                "Ghi nhận lần đầu",
                [new FarmTaskActualSupplyInput(supplyA.Id, 10m), new FarmTaskActualSupplyInput(supplyB.Id, 5m)],
                null,
                task.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, step1Res.StatusCode);
        var step1Data = (await step1Res.ReadJsonAsync(ct)).GetProperty("data");
        var v1 = step1Data.GetProperty("version").GetUInt32();
        var txA1 = step1Data.GetProperty("supplyUsages").EnumerateArray()
            .Single(u => u.GetProperty("supplyId").GetGuid() == supplyA.Id)
            .GetProperty("stockTransactionId").GetGuid();

        // Bước 2: Gửi lại đúng lượng 10 kg supplyA và 5 kg supplyB, chỉ đổi fieldNote -> không sinh thêm giao dịch xuất mới (BR-TSK-08)
        var step2Res = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done,
                initialDate,
                65,
                null,
                "Bổ sung ghi chú",
                [new FarmTaskActualSupplyInput(supplyA.Id, 10m), new FarmTaskActualSupplyInput(supplyB.Id, 5m)],
                null,
                v1),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, step2Res.StatusCode);
        var step2Data = (await step2Res.ReadJsonAsync(ct)).GetProperty("data");
        var v2 = step2Data.GetProperty("version").GetUInt32();
        var txA2 = step2Data.GetProperty("supplyUsages").EnumerateArray()
            .Single(u => u.GetProperty("supplyId").GetGuid() == supplyA.Id)
            .GetProperty("stockTransactionId").GetGuid();
        Assert.Equal(txA1, txA2);

        // Bước 3: Sửa lượng supplyA (10 -> 6) mà không có lý do -> VALIDATION_ERROR
        var noReasonRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done,
                initialDate,
                65,
                null,
                "Bổ sung ghi chú",
                [new FarmTaskActualSupplyInput(supplyA.Id, 6m), new FarmTaskActualSupplyInput(supplyB.Id, 5m)],
                null,
                v2),
            FarmTaskTestData.JsonOptions,
            ct);
        await noReasonRes.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);

        // Bước 4: Sửa supplyA (10 -> 6), bỏ hẳn supplyB và sửa performedDate (2026-10-12) có lý do -> Void cả 2 tx cũ, tạo tx mới -6 cho A
        var step4Res = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done,
                new DateOnly(2026, 10, 12),
                65,
                null,
                "Nhập nhầm lượng phân",
                [new FarmTaskActualSupplyInput(supplyA.Id, 6m)],
                "Nhập sai số lượng thực tế",
                v2),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, step4Res.StatusCode);
        var step4Data = (await step4Res.ReadJsonAsync(ct)).GetProperty("data");
        Assert.NotEqual(System.Text.Json.JsonValueKind.Null, step4Data.GetProperty("updatedAt").ValueKind);
        var usagesAfter = step4Data.GetProperty("supplyUsages").EnumerateArray().ToList();
        Assert.Single(usagesAfter);
        Assert.Equal(supplyA.Id, usagesAfter[0].GetProperty("supplyId").GetGuid());
        Assert.Equal(6m, usagesAfter[0].GetProperty("actualQuantity").GetDecimal());
        Assert.Equal(44m, usagesAfter[0].GetProperty("currentStock").GetDecimal());

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var oldTxA = await db.StockTransactions.SingleAsync(t => t.Id == txA1, ct);
        Assert.NotNull(oldTxA.VoidedAt);
        Assert.Equal("Nhập sai số lượng thực tế", oldTxA.VoidReason);
        Assert.Equal(initialDate, oldTxA.TransactionDate);
        Assert.Equal(1, await db.FarmTaskSupplyUsages.CountAsync(u => u.FarmTaskId == task.Id, ct));

        // Chi phí vật tư của mùa vụ chỉ còn giao dịch hiệu lực cho lượng mới (6m của supplyA)
        var activeOutTxs = await db.StockTransactions
            .Where(t => t.SeasonId == season.Id && t.Type == StockTransactionType.Out && t.VoidedAt == null)
            .ToListAsync(ct);
        var activeOutTx = Assert.Single(activeOutTxs);
        Assert.Equal(supplyA.Id, activeOutTx.SupplyId);
        Assert.Equal(-6m, activeOutTx.Quantity);
        Assert.Equal(6m * activeOutTx.UnitCost, activeOutTx.TotalCost);
    }

    [Fact(DisplayName = "BR-TSK-05, BR-TSK-06, BR-SEA-10: Kiểm tra điều kiện trạng thái công việc, ngày tương lai, WaitingForSupply->Pending và mùa vụ khi ghi kết quả")]
    public async Task RecordResult_InvalidStates_Rejected()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var customFactory = new FarmTaskTestData.FixedClockFactory(
            factory.Postgres,
            new DateTimeOffset(2026, 10, 10, 5, 0, 0, TimeSpan.Zero));

        var household = await customFactory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(customFactory.Postgres, household, "TD001", ct);
        var plannedSeason = await TestData.CreateSeasonAsync(customFactory.Postgres, household, plot, SeasonStatus.Planned, ct);
        var activeSeason = await TestData.CreateSeasonAsync(customFactory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        var closedSeason = await TestData.CreateSeasonAsync(customFactory.Postgres, household, plot, SeasonStatus.Closed, ct);

        var plannedSeasonTask = await FarmTaskTestData.CreateTaskAsync(
            customFactory.Postgres, household, plannedSeason, new DateOnly(2026, 10, 5), ct);
        var doneTask = await FarmTaskTestData.CreateTaskAsync(
            customFactory.Postgres, household, activeSeason, new DateOnly(2026, 10, 6), ct,
            status: FarmTaskStatus.Done);
        var closedDoneTask = await FarmTaskTestData.CreateTaskAsync(
            customFactory.Postgres, household, closedSeason, new DateOnly(2026, 10, 6), ct,
            status: FarmTaskStatus.Done);
        var cancelledTask = await FarmTaskTestData.CreateTaskAsync(
            customFactory.Postgres, household, activeSeason, new DateOnly(2026, 10, 7), ct,
            status: FarmTaskStatus.Cancelled);
        var waitingTask = await FarmTaskTestData.CreateTaskAsync(
            customFactory.Postgres, household, activeSeason, new DateOnly(2026, 10, 8), ct,
            status: FarmTaskStatus.WaitingForSupply);

        var ownerClient = customFactory.CreateClientFor(household.Owner);

        // Mùa vụ Planned không được ghi kết quả -> SEASON_INVALID_STATE
        var plannedRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{plannedSeasonTask.Id}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.Done, new DateOnly(2026, 10, 5), null, null, null, null, null, plannedSeasonTask.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        await plannedRes.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SeasonInvalidState, ct);

        // Bổ sung việc Done khi mùa vụ Closed -> SEASON_INVALID_STATE
        var closedRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{closedDoneTask.Id}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.Done, new DateOnly(2026, 10, 6), null, null, "Bổ sung", null, null, closedDoneTask.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        await closedRes.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SeasonInvalidState, ct);

        // Done không quay về WaitingForSupply -> TASK_INVALID_STATE
        var revertDoneRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{doneTask.Id}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.WaitingForSupply, null, null, null, null, null, null, doneTask.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        await revertDoneRes.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskInvalidState, ct);

        // Cancelled không ghi được kết quả -> TASK_INVALID_STATE
        var cancelledRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{cancelledTask.Id}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.Done, new DateOnly(2026, 10, 7), null, null, null, null, null, cancelledTask.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        await cancelledRes.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskInvalidState, ct);

        // Done thiếu performedDate -> VALIDATION_ERROR (BR-TSK-05)
        var pendingTask = await FarmTaskTestData.CreateTaskAsync(
            customFactory.Postgres, household, activeSeason, new DateOnly(2026, 10, 8), ct);
        var missingDateRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{pendingTask.Id}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.Done, null, null, null, null, null, null, pendingTask.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        await missingDateRes.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);

        // Ngày thực hiện ở tương lai -> VALIDATION_ERROR (BR-GEN-05)
        var futureDateRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{pendingTask.Id}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.Done, new DateOnly(2026, 10, 11), null, null, null, null, null, pendingTask.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        await futureDateRes.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);

        // WaitingForSupply quay về Pending khi đã có vật tư -> 200 OK
        var backToPendingRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{waitingTask.Id}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.Pending, null, null, null, "Đã nhập thêm vật tư", null, null, waitingTask.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, backToPendingRes.StatusCode);
        var backToPendingData = (await backToPendingRes.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal("Pending", backToPendingData.GetProperty("status").GetString());
    }

    [Fact(DisplayName = "FR-TSK-10, BR-TSK-07, BR-USR-14, TC-20(b): Nhân công chỉ xem việc mình, JSON bỏ trường tồn kho/người tạo, và không ghi được vật tư")]
    public async Task WorkerAndMemberScope_EnforcesBrUsr14AndBrTsk07()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Member, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);

        var supply = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);

        var workerTask = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 10, 10), ct,
            assignee: household.Worker,
            createdBy: household.Owner,
            supplies: (supply, 5m, null, null));

        var ownerTask = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 10, 11), ct,
            assignee: household.Owner,
            createdBy: household.Owner);

        var workerClient = factory.CreateClientFor(household.Worker);

        // TC-20(b): Nhân công xem công việc giao cho người khác -> NOT_FOUND
        var otherTaskRes = await workerClient.GetAsync($"{TasksPath}/{ownerTask.Id}", ct);
        await otherTaskRes.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);

        // BR-USR-14: Nhân công xem việc của mình -> không chứa các trường tồn kho, người tạo, giao dịch kho
        var getRes = await workerClient.GetAsync($"{TasksPath}/{workerTask.Id}", ct);
        Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);
        var detail = (await getRes.ReadJsonAsync(ct)).GetProperty("data");
        Assert.False(detail.TryGetProperty("createdById", out _));
        Assert.False(detail.TryGetProperty("createdByName", out _));
        var workerSupply = detail.GetProperty("supplyUsages")[0];
        Assert.False(workerSupply.TryGetProperty("currentStock", out _));
        Assert.False(workerSupply.TryGetProperty("actualQuantity", out _));
        Assert.False(workerSupply.TryGetProperty("stockTransactionId", out _));

        // Thành viên (không phải người tạo và không phải người được giao) ghi kết quả việc của Worker -> FORBIDDEN
        var memberClient = factory.CreateClientFor(household.Member);
        var memberForbiddenRes = await memberClient.PostAsJsonAsync(
            $"{TasksPath}/{workerTask.Id}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.Done, new DateOnly(2026, 10, 10), null, null, null, null, null, workerTask.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        await memberForbiddenRes.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);

        // BR-TSK-07: Nhân công cố gửi supplies -> FORBIDDEN
        var workerSupplyRes = await workerClient.PostAsJsonAsync(
            $"{TasksPath}/{workerTask.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done,
                new DateOnly(2026, 10, 10),
                null,
                null,
                null,
                [new FarmTaskActualSupplyInput(supply.Id, 2m)],
                null,
                workerTask.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        await workerSupplyRes.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);

        // Nhân công ghi hoàn thành hợp lệ (không supplies) -> 200 OK và JSON vẫn bỏ trường tồn kho/người tạo
        var workerOkRes = await workerClient.PostAsJsonAsync(
            $"{TasksPath}/{workerTask.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done,
                new DateOnly(2026, 10, 10),
                50,
                "Cỏ mọc dày ở góc đông",
                "Đất đủ ẩm",
                null,
                null,
                workerTask.Version),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, workerOkRes.StatusCode);
        var workerOkData = (await workerOkRes.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal("Done", workerOkData.GetProperty("status").GetString());
        Assert.False(workerOkData.TryGetProperty("createdById", out _));

        // FR-TSK-07: Nhân công không được bổ sung sau khi việc đã Done -> FORBIDDEN
        var workerVersionAfterDone = workerOkData.GetProperty("version").GetUInt32();
        var workerSupplementRes = await workerClient.PostAsJsonAsync(
            $"{TasksPath}/{workerTask.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done,
                new DateOnly(2026, 10, 10),
                55,
                null,
                "Cố bổ sung",
                null,
                null,
                workerVersionAfterDone),
            FarmTaskTestData.JsonOptions,
            ct);
        await workerSupplementRes.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
    }

    [Fact(DisplayName = "BR-USR-14: Nhân công đọc chi tiết và danh sách công việc được giao thấy vị trí thửa")]
    public async Task Worker_ReadAssignedTask_SeesPlotLocationDescription()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD009", ct);
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            var entity = await db.Plots.SingleAsync(p => p.Id == plot.Id, ct);
            entity.LocationDescription = "Ruộng sau nhà";
            await db.SaveChangesAsync(ct);
        }

        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);
        var task = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 10, 10), ct,
            assignee: household.Worker,
            createdBy: household.Owner);

        var workerClient = factory.CreateClientFor(household.Worker);

        var detailRes = await workerClient.GetAsync($"{TasksPath}/{task.Id}", ct);
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        var detailData = (await detailRes.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal("TD009", detailData.GetProperty("plotCode").GetString());
        Assert.Equal("Ruộng sau nhà", detailData.GetProperty("plotLocationDescription").GetString());
        Assert.False(detailData.TryGetProperty("createdById", out _));

        var listRes = await workerClient.GetAsync(TasksPath, ct);
        Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);
        var listItems = (await listRes.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal(1, listItems.GetArrayLength());
        Assert.Equal("Ruộng sau nhà", listItems[0].GetProperty("plotLocationDescription").GetString());
    }

    [Fact(DisplayName = "FR-TSK-12, BR-TSK-13: Lọc việc xong chưa ghi vật tư theo phạm vi và tự ẩn khi đã ghi đủ")]
    public async Task GetList_UnrecordedSupply_FiltersByRuleAndPermissionScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD010", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Member, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);

        var supply = await SupplyTestData.CreateSupplyAsync(
            factory.Postgres, household, "VT010", ct, name: "Phân Ure", minStockLevel: 5m);
        await SupplyTestData.CreateTransactionAsync(
            factory.Postgres, household, supply, StockTransactionType.In, 50m, ct, unitCost: 15_000m);

        // Việc 1: Chủ hộ tạo, giao cho Nhân công, có vật tư dự kiến
        var ownerCreatedTask = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 10, 10), ct,
            assignee: household.Worker,
            createdBy: household.Owner,
            supplies: (supply, 10m, null, null));

        // Việc 2: Thành viên hộ tạo, giao cho Nhân công, có vật tư dự kiến
        var memberCreatedTask = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 10, 11), ct,
            assignee: household.Worker,
            createdBy: household.Member,
            supplies: (supply, 5m, null, null));

        // Nhân công báo Done cả hai việc
        var workerClient = factory.CreateClientFor(household.Worker);
        foreach (var task in new[] { ownerCreatedTask, memberCreatedTask })
        {
            var doneRes = await workerClient.PostAsJsonAsync(
                $"{TasksPath}/{task.Id}/record-result",
                new RecordFarmTaskResultRequest(
                    FarmTaskStatus.Done,
                    new DateOnly(2026, 10, 11),
                    60,
                    null,
                    "Xong",
                    null,
                    null,
                    task.Version),
                FarmTaskTestData.JsonOptions,
                ct);
            Assert.Equal(HttpStatusCode.OK, doneRes.StatusCode);
        }

        // Chủ hộ thấy cả 2 việc chưa ghi vật tư
        var ownerClient = factory.CreateClientFor(household.Owner);
        var ownerListRes = await ownerClient.GetAsync($"{TasksPath}?unrecordedSupply=true", ct);
        Assert.Equal(HttpStatusCode.OK, ownerListRes.StatusCode);
        var ownerItems = (await ownerListRes.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(2, ownerItems.Count);
        Assert.All(ownerItems, item =>
        {
            Assert.True(item.GetProperty("hasUnrecordedSupplyUsage").GetBoolean());
            Assert.Equal("Phân Ure", item.GetProperty("unrecordedSupplyNames")[0].GetString());
        });

        // Thành viên hộ chỉ thấy việc do mình tạo, không thấy việc Chủ hộ tạo cho Nhân công
        var memberClient = factory.CreateClientFor(household.Member);
        var memberListRes = await memberClient.GetAsync($"{TasksPath}?unrecordedSupply=true", ct);
        Assert.Equal(HttpStatusCode.OK, memberListRes.StatusCode);
        var memberItems = (await memberListRes.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray().ToList();
        Assert.Single(memberItems);
        Assert.Equal(memberCreatedTask.Id, memberItems[0].GetProperty("id").GetGuid());

        // Nhân công gọi ?unrecordedSupply=true trả danh sách rỗng
        var workerListRes = await workerClient.GetAsync($"{TasksPath}?unrecordedSupply=true", ct);
        Assert.Equal(HttpStatusCode.OK, workerListRes.StatusCode);
        Assert.Equal(0, (await workerListRes.ReadJsonAsync(ct)).GetProperty("data").GetArrayLength());

        // Chủ hộ ghi vật tư thực dùng cho việc 1 -> việc 1 ra khỏi danh sách
        var detail1 = (await (await ownerClient.GetAsync($"{TasksPath}/{ownerCreatedTask.Id}", ct)).ReadJsonAsync(ct))
            .GetProperty("data");
        var version1 = detail1.GetProperty("version").GetUInt32();
        var recordSupplyRes = await ownerClient.PostAsJsonAsync(
            $"{TasksPath}/{ownerCreatedTask.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done,
                new DateOnly(2026, 10, 11),
                60,
                null,
                "Đã bổ sung vật tư",
                [new FarmTaskActualSupplyInput(supply.Id, 10m)],
                null,
                version1),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, recordSupplyRes.StatusCode);

        var ownerAfterRes = await ownerClient.GetAsync($"{TasksPath}?unrecordedSupply=true", ct);
        Assert.Equal(HttpStatusCode.OK, ownerAfterRes.StatusCode);
        var ownerAfterItems = (await ownerAfterRes.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray().ToList();
        Assert.Single(ownerAfterItems);
        Assert.Equal(memberCreatedTask.Id, ownerAfterItems[0].GetProperty("id").GetGuid());
    }

    [Fact(DisplayName = "BR-GEN-12, BR-GEN-15: Hai mùa vụ cùng hộ đồng thời xuất vật tư (nhập Y trước X) không khóa chéo và sinh đủ 3 mã XK riêng")]
    public async Task RecordResult_TwoSeasonsConcurrentStockOut_NoDeadlockAndUniqueLookupCodes()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot1 = await TestData.CreatePlotAsync(factory.Postgres, household, "TD031", ct);
        var plot2 = await TestData.CreatePlotAsync(factory.Postgres, household, "TD032", ct);
        var season1 = await TestData.CreateSeasonAsync(factory.Postgres, household, plot1, SeasonStatus.InProgress, ct);
        var season2 = await TestData.CreateSeasonAsync(factory.Postgres, household, plot2, SeasonStatus.InProgress, ct);

        var sA = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT031", ct, name: "Vật tư A");
        var sB = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT032", ct, name: "Vật tư B");
        var (supplyX, supplyY) = sA.Id.CompareTo(sB.Id) < 0 ? (sA, sB) : (sB, sA);

        await SupplyTestData.CreateTransactionAsync(
            factory.Postgres, household, supplyX, StockTransactionType.In, 100m, ct, unitCost: 10_000m);
        await SupplyTestData.CreateTransactionAsync(
            factory.Postgres, household, supplyY, StockTransactionType.In, 100m, ct, unitCost: 20_000m);

        var task1 = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season1, new DateOnly(2026, 11, 20), ct,
            assignee: household.Owner, createdBy: household.Owner);
        var task2 = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season2, new DateOnly(2026, 11, 20), ct,
            assignee: household.Owner, createdBy: household.Owner);

        var owner = factory.CreateClientFor(household.Owner);
        var v1 = (await (await owner.GetAsync($"{TasksPath}/{task1.Id}", ct)).ReadJsonAsync(ct)).GetProperty("data").GetProperty("version").GetUInt32();
        var v2 = (await (await owner.GetAsync($"{TasksPath}/{task2.Id}", ct)).ReadJsonAsync(ct)).GetProperty("data").GetProperty("version").GetUInt32();

        // Điểm đồng bộ: việc 1 dừng ngay sau khi giữ dòng đếm lookup_code_counters lần đầu;
        // nếu có khóa thêm supplies sau khi đã giữ dòng đếm thì ghi nhận vi phạm và sẽ tạo vòng khóa chéo với việc 2.
        var task1HitCounter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseTask1 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var interceptor1 = new SupplyCounterLockOrderInterceptor(task1HitCounter, releaseTask1);

        var task2AboutToLockY = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var task2LockedY = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseTask2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var interceptor2 = new PauseAfterSupplyLockInterceptor(task2AboutToLockY, task2LockedY, releaseTask2);

        await using var factory1 = new InterceptedTaskApiFactory(factory.Postgres, interceptor1);
        await using var factory2 = new InterceptedTaskApiFactory(factory.Postgres, interceptor2);
        using var owner1 = factory1.CreateClientFor(household.Owner);
        using var owner2 = factory2.CreateClientFor(household.Owner);

        // Cố tình truyền Y trước X trong request của việc 1 để kiểm tra sắp xếp thứ tự khóa.
        var req1 = new RecordFarmTaskResultRequest(
            FarmTaskStatus.Done,
            new DateOnly(2026, 11, 20),
            60,
            null,
            null,
            [new FarmTaskActualSupplyInput(supplyY.Id, 20m), new FarmTaskActualSupplyInput(supplyX.Id, 10m)],
            null,
            v1);

        var req2 = new RecordFarmTaskResultRequest(
            FarmTaskStatus.Done,
            new DateOnly(2026, 11, 20),
            45,
            null,
            null,
            [new FarmTaskActualSupplyInput(supplyY.Id, 15m)],
            null,
            v2);

        var call1 = owner1.PostAsJsonAsync($"{TasksPath}/{task1.Id}/record-result", req1, FarmTaskTestData.JsonOptions, ct);
        await task1HitCounter.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);

        var call2 = owner2.PostAsJsonAsync($"{TasksPath}/{task2.Id}/record-result", req2, FarmTaskTestData.JsonOptions, ct);

        // Chờ việc 2 thực sự đi tới lệnh khóa Y (hết thời gian thì fail test, không dùng Task.Delay cố định).
        await task2AboutToLockY.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
        releaseTask2.SetResult();
        releaseTask1.SetResult();

        var res1 = await call1.WaitAsync(TimeSpan.FromSeconds(15), ct);
        var res2 = await call2.WaitAsync(TimeSpan.FromSeconds(15), ct);

        Assert.Equal(HttpStatusCode.OK, res1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, res2.StatusCode);
        Assert.False(interceptor1.LockedNewSupplyAfterCounter);
        // Dù đầu vào truyền Y trước X, thứ tự khóa lần đầu trước khi cấp mã XK vẫn phải đúng X rồi Y.
        Assert.Equal([supplyX.Id, supplyY.Id], interceptor1.FirstLockedOrderBeforeCounter);

        await using var check = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var outTxs = await check.StockTransactions.AsNoTracking()
            .Where(t => t.Type == StockTransactionType.Out && t.VoidedAt == null)
            .ToListAsync(ct);

        Assert.Equal(3, outTxs.Count);
        Assert.Equal(3, outTxs.Select(t => t.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.All(outTxs, t => Assert.StartsWith("XK", t.Code, StringComparison.Ordinal));

        var totalX = await check.StockTransactions.AsNoTracking()
            .Where(t => t.SupplyId == supplyX.Id && t.VoidedAt == null)
            .SumAsync(t => t.Quantity, ct);
        var totalY = await check.StockTransactions.AsNoTracking()
            .Where(t => t.SupplyId == supplyY.Id && t.VoidedAt == null)
            .SumAsync(t => t.Quantity, ct);

        Assert.Equal(90m, totalX);
        Assert.Equal(65m, totalY);

        var usages1 = await check.FarmTaskSupplyUsages.AsNoTracking().Where(u => u.FarmTaskId == task1.Id).ToListAsync(ct);
        var usages2 = await check.FarmTaskSupplyUsages.AsNoTracking().Where(u => u.FarmTaskId == task2.Id).ToListAsync(ct);
        Assert.Equal(2, usages1.Count);
        var usage2Y = Assert.Single(usages2);
        var usage1X = Assert.Single(usages1, u => u.SupplyId == supplyX.Id);
        var usage1Y = Assert.Single(usages1, u => u.SupplyId == supplyY.Id);

        Assert.NotNull(usage1X.StockTransactionId);
        Assert.NotNull(usage1Y.StockTransactionId);
        Assert.NotNull(usage2Y.StockTransactionId);

        var linkedTxIds = new[]
        {
            usage1X.StockTransactionId!.Value,
            usage1Y.StockTransactionId!.Value,
            usage2Y.StockTransactionId!.Value,
        };
        Assert.Equal(3, linkedTxIds.Distinct().Count());

        var txById = outTxs.ToDictionary(t => t.Id);
        var tx1X = txById[usage1X.StockTransactionId.Value];
        Assert.Equal(season1.Id, tx1X.SeasonId);
        Assert.Equal(supplyX.Id, tx1X.SupplyId);
        Assert.Equal(-10m, tx1X.Quantity);

        var tx1Y = txById[usage1Y.StockTransactionId.Value];
        Assert.Equal(season1.Id, tx1Y.SeasonId);
        Assert.Equal(supplyY.Id, tx1Y.SupplyId);
        Assert.Equal(-20m, tx1Y.Quantity);

        var tx2Y = txById[usage2Y.StockTransactionId.Value];
        Assert.Equal(season2.Id, tx2Y.SeasonId);
        Assert.Equal(supplyY.Id, tx2Y.SupplyId);
        Assert.Equal(-15m, tx2Y.Quantity);
    }

    [Fact(DisplayName = "BR-TSK-08, BR-TSK-10, BR-SUP-07: Thiếu tồn không lưu nửa chừng; sửa lượng, bỏ vật tư và gửi lại không trừ hai lần")]
    public async Task RecordResult_InsufficientStockEditRemoveAndRetry_AtomicAndIdempotent()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD033", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        var supplyX = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT033", ct, name: "Vật tư X");
        var supplyY = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT034", ct, name: "Vật tư Y");
        await SupplyTestData.CreateTransactionAsync(factory.Postgres, household, supplyX, StockTransactionType.In, 50m, ct, unitCost: 10_000m);
        await SupplyTestData.CreateTransactionAsync(factory.Postgres, household, supplyY, StockTransactionType.In, 5m, ct, unitCost: 20_000m);

        var task = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 11, 20), ct,
            assignee: household.Owner, createdBy: household.Owner);
        var otherTask = await FarmTaskTestData.CreateTaskAsync(
            factory.Postgres, household, season, new DateOnly(2026, 11, 20), ct,
            assignee: household.Owner, createdBy: household.Owner);

        var owner = factory.CreateClientFor(household.Owner);

        // Việc khác xuất 10 X trước để kiểm tra không bị ảnh hưởng bởi các thao tác trên task.
        var otherV = (await (await owner.GetAsync($"{TasksPath}/{otherTask.Id}", ct)).ReadJsonAsync(ct)).GetProperty("data").GetProperty("version").GetUInt32();
        var otherRes = await owner.PostAsJsonAsync(
            $"{TasksPath}/{otherTask.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done, new DateOnly(2026, 11, 20), 30, null, null,
                [new FarmTaskActualSupplyInput(supplyX.Id, 10m)], null, otherV),
            FarmTaskTestData.JsonOptions, ct);
        Assert.Equal(HttpStatusCode.OK, otherRes.StatusCode);

        // 1. Thiếu tồn ở Y (cần 10 > 5) dù X đủ (cần 10 <= 40) -> INSUFFICIENT_STOCK, không lưu nửa chừng X.
        var v0 = (await (await owner.GetAsync($"{TasksPath}/{task.Id}", ct)).ReadJsonAsync(ct)).GetProperty("data").GetProperty("version").GetUInt32();
        var failRes = await owner.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done, new DateOnly(2026, 11, 20), 30, null, null,
                [new FarmTaskActualSupplyInput(supplyX.Id, 10m), new FarmTaskActualSupplyInput(supplyY.Id, 10m)], null, v0),
            FarmTaskTestData.JsonOptions, ct);
        await failRes.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.InsufficientStock, ct);

        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            Assert.Equal(40m, await db.StockTransactions.Where(t => t.SupplyId == supplyX.Id && t.VoidedAt == null).SumAsync(t => t.Quantity, ct));
            Assert.Equal(5m, await db.StockTransactions.Where(t => t.SupplyId == supplyY.Id && t.VoidedAt == null).SumAsync(t => t.Quantity, ct));
        }

        // 2. Gửi hợp lệ: X=10, Y=3 -> thành công.
        var okRes = await owner.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done, new DateOnly(2026, 11, 20), 30, null, null,
                [new FarmTaskActualSupplyInput(supplyX.Id, 10m), new FarmTaskActualSupplyInput(supplyY.Id, 3m)], null, v0),
            FarmTaskTestData.JsonOptions, ct);
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
        var v1 = (await okRes.ReadJsonAsync(ct)).GetProperty("data").GetProperty("version").GetUInt32();

        // 3. Gửi lại cùng lượng -> không trừ hai lần.
        var retryRes = await owner.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done, new DateOnly(2026, 11, 20), 30, null, "Ghi chú thêm",
                [new FarmTaskActualSupplyInput(supplyX.Id, 10m), new FarmTaskActualSupplyInput(supplyY.Id, 3m)], null, v1),
            FarmTaskTestData.JsonOptions, ct);
        Assert.Equal(HttpStatusCode.OK, retryRes.StatusCode);
        var v2 = (await retryRes.ReadJsonAsync(ct)).GetProperty("data").GetProperty("version").GetUInt32();

        // 4. Sửa lượng X từ 10 -> 15 và bỏ Y (có lý do).
        var editRes = await owner.PostAsJsonAsync(
            $"{TasksPath}/{task.Id}/record-result",
            new RecordFarmTaskResultRequest(
                FarmTaskStatus.Done, new DateOnly(2026, 11, 20), 30, null, "Cập nhật lượng",
                [new FarmTaskActualSupplyInput(supplyX.Id, 15m)], "Cân lại thực tế", v2),
            FarmTaskTestData.JsonOptions, ct);
        Assert.Equal(HttpStatusCode.OK, editRes.StatusCode);

        await using var check = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        // X còn: 50 - 10 (otherTask) - 15 (task) = 25; Y hoàn lại đủ 5.
        Assert.Equal(25m, await check.StockTransactions.Where(t => t.SupplyId == supplyX.Id && t.VoidedAt == null).SumAsync(t => t.Quantity, ct));
        Assert.Equal(5m, await check.StockTransactions.Where(t => t.SupplyId == supplyY.Id && t.VoidedAt == null).SumAsync(t => t.Quantity, ct));

        var otherUsage = await check.FarmTaskSupplyUsages.AsNoTracking().SingleAsync(u => u.FarmTaskId == otherTask.Id, ct);
        var otherTx = await check.StockTransactions.AsNoTracking().SingleAsync(t => t.Id == otherUsage.StockTransactionId, ct);
        Assert.Null(otherTx.VoidedAt);
    }

    private sealed class InterceptedTaskApiFactory(PostgresFixture postgres, params IInterceptor[] interceptors) : ApiFactory(postgres)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
                services.AddDbContext<AppDbContext>((_, options) => options.AddInterceptors(interceptors)));
        }
    }

    private sealed class SupplyCounterLockOrderInterceptor(
        TaskCompletionSource hitCounter,
        TaskCompletionSource release) : SaveChangesInterceptor, IDbCommandInterceptor
    {
        private readonly List<Guid> _firstLockedOrderBeforeCounter = [];
        private int _counterTouched;
        private int _paused;

        public bool LockedNewSupplyAfterCounter { get; private set; }

        public IReadOnlyList<Guid> FirstLockedOrderBeforeCounter
        {
            get
            {
                lock (_firstLockedOrderBeforeCounter)
                {
                    return _firstLockedOrderBeforeCounter.ToList();
                }
            }
        }

        public ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM supplies", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("FOR UPDATE", StringComparison.OrdinalIgnoreCase))
            {
                var supplyId = command.Parameters
                    .Cast<DbParameter>()
                    .Select(p => p.Value)
                    .OfType<Guid>()
                    .FirstOrDefault();

                if (supplyId != Guid.Empty)
                {
                    if (Volatile.Read(ref _counterTouched) == 0)
                    {
                        lock (_firstLockedOrderBeforeCounter)
                        {
                            if (!_firstLockedOrderBeforeCounter.Contains(supplyId))
                            {
                                _firstLockedOrderBeforeCounter.Add(supplyId);
                            }
                        }
                    }
                    else
                    {
                        lock (_firstLockedOrderBeforeCounter)
                        {
                            if (!_firstLockedOrderBeforeCounter.Contains(supplyId))
                            {
                                LockedNewSupplyAfterCounter = true;
                            }
                        }
                    }
                }
            }

            return ValueTask.FromResult(result);
        }

        public override async ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Exchange(ref _counterTouched, 1);
            if (Interlocked.Exchange(ref _paused, 1) == 0)
            {
                hitCounter.TrySetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }

            return await base.SavedChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class PauseAfterSupplyLockInterceptor(
        TaskCompletionSource aboutToLockSupply,
        TaskCompletionSource lockedSupply,
        TaskCompletionSource release) : DbCommandInterceptor
    {
        private int _executingArmed = 1;
        private int _executedArmed = 1;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM supplies", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("FOR UPDATE", StringComparison.OrdinalIgnoreCase)
                && Interlocked.Exchange(ref _executingArmed, 0) == 1)
            {
                aboutToLockSupply.TrySetResult();
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM supplies", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("FOR UPDATE", StringComparison.OrdinalIgnoreCase)
                && Interlocked.Exchange(ref _executedArmed, 0) == 1)
            {
                lockedSupply.TrySetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }

            return await base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }
    }
}
