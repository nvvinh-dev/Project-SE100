using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.FarmTasks;
using HouseholdFarm.Api.Features.Seasons;
using HouseholdFarm.Api.Tests.Features.Supplies;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Tests.Features.FarmTasks;

/// <summary>
/// Kiểm thử lần giao việc, nhận việc và chặn tự ghi kết quả khi chưa nhận (FR-TSK-13, BR-TSK-14, BR-TSK-15, BR-TSK-16, TC-28).
/// </summary>
public class FarmTaskAssignmentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string TasksPath = "/api/farm-tasks";
    private static readonly DateOnly ScheduledDate = new(2026, 11, 20);
    private static readonly DateOnly PerformedDate = new(2026, 11, 20);

    [Fact(DisplayName = "TC-28: Nhân công chưa nhận thì không tự ghi được; nhận rồi ghi thì lần giao Closed; Chủ hộ ghi thay việc chưa nhận")]
    public async Task TC28_RecordResult_AssigneeNotAccepted_RejectedUntilAccept()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var supply = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);
        await SupplyTestData.CreateTransactionAsync(
            factory.Postgres, household, supply, StockTransactionType.In, 50m, ct, unitCost: 10_000m);

        var owner = factory.CreateClientFor(household.Owner);
        var worker = factory.CreateClientFor(household.Worker);

        var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct, supplyId: supply.Id);
        var assignment = task.GetProperty("currentAssignment");
        Assert.Equal("Pending", assignment.GetProperty("status").GetString());
        Assert.Equal(household.Owner.Id, assignment.GetProperty("assignedById").GetGuid());
        Assert.Equal(JsonValueKind.Null, assignment.GetProperty("acceptedAt").ValueKind);

        // (a) Chưa nhận: TASK_NOT_ACCEPTED, công việc giữ nguyên, kho không đổi.
        var notAccepted = await RecordDoneAsync(worker, task, ct);
        await notAccepted.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskNotAccepted, ct);
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            var saved = await db.FarmTasks.AsNoTracking().SingleAsync(t => t.Id == Id(task), ct);
            Assert.Equal(FarmTaskStatus.Pending, saved.Status);
            Assert.Equal(1, await db.StockTransactions.CountAsync(ct));
        }

        // (b) Nhận việc (nhận không trừ kho), nhận lần hai không đổi gì, rồi ghi kết quả.
        var accepted = await AcceptAsync(worker, Id(task), ct);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var acceptedAssignment = (await accepted.ReadJsonAsync(ct)).GetProperty("data").GetProperty("currentAssignment");
        Assert.Equal("Accepted", acceptedAssignment.GetProperty("status").GetString());
        var acceptedAt = acceptedAssignment.GetProperty("acceptedAt").GetDateTime();

        var acceptedAgain = await AcceptAsync(worker, Id(task), ct);
        Assert.Equal(HttpStatusCode.OK, acceptedAgain.StatusCode);
        Assert.Equal(
            acceptedAt,
            (await acceptedAgain.ReadJsonAsync(ct)).GetProperty("data").GetProperty("currentAssignment").GetProperty("acceptedAt").GetDateTime());

        var recorded = await RecordDoneAsync(worker, task, ct);
        Assert.Equal(HttpStatusCode.OK, recorded.StatusCode);
        Assert.Equal(
            JsonValueKind.Null,
            (await recorded.ReadJsonAsync(ct)).GetProperty("data").GetProperty("currentAssignment").ValueKind);

        // (c) Việc khác chưa nhận: Chủ hộ ghi thay, lần giao Pending chuyển Closed.
        var other = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);
        var onBehalf = await RecordDoneAsync(owner, other, ct);
        Assert.Equal(HttpStatusCode.OK, onBehalf.StatusCode);

        await using var check = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var assignments = await check.FarmTaskAssignments.AsNoTracking().ToListAsync(ct);
        Assert.Equal(2, assignments.Count);
        Assert.All(assignments, a => Assert.Equal(FarmTaskAssignmentStatus.Closed, a.Status));
        Assert.NotNull(assignments.Single(a => a.FarmTaskId == Id(task)).AcceptedAt);
        Assert.Null(assignments.Single(a => a.FarmTaskId == Id(other)).AcceptedAt);
        Assert.Equal(1, await check.StockTransactions.CountAsync(ct));
    }

    [Fact(DisplayName = "BR-TSK-14: Tự giao cho mình, giao cho Chủ hộ thì coi như đã nhận; người giao là người làm thao tác")]
    public async Task Create_SelfOrOwnerAssignee_AutoAccepted()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var member = factory.CreateClientFor(household.Member);

        var self = await CreateTaskAsync(member, season.Id, household.Member.Id, ct);
        var toOwner = await CreateTaskAsync(member, season.Id, household.Owner.Id, ct);
        var unassigned = await CreateTaskAsync(member, season.Id, null, ct);

        foreach (var task in new[] { self, toOwner })
        {
            var assignment = task.GetProperty("currentAssignment");
            Assert.Equal("Accepted", assignment.GetProperty("status").GetString());
            Assert.Equal(household.Member.Id, assignment.GetProperty("assignedById").GetGuid());
            Assert.NotEqual(JsonValueKind.Null, assignment.GetProperty("acceptedAt").ValueKind);
        }

        Assert.Equal(JsonValueKind.Null, unassigned.GetProperty("currentAssignment").ValueKind);

        // Thành viên tự giao thì tự ghi được ngay.
        var recorded = await RecordDoneAsync(member, self, ct);
        Assert.Equal(HttpStatusCode.OK, recorded.StatusCode);
    }

    [Fact(DisplayName = "BR-TSK-16: Thành viên được giao chưa nhận thì không tự ghi; người tạo công việc ghi thay được")]
    public async Task RecordResult_MemberAssigneeOrCreator_FollowsAcceptanceRule()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var member = factory.CreateClientFor(household.Member);

        // Việc do Chủ hộ tạo, giao cho Thành viên: Thành viên chưa nhận thì bị chặn.
        var byOwner = await CreateTaskAsync(owner, season.Id, household.Member.Id, ct);
        var blocked = await RecordDoneAsync(member, byOwner, ct);
        await blocked.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskNotAccepted, ct);

        // Việc do Thành viên tạo, giao cho Nhân công: Thành viên là người tạo nên ghi thay được.
        var byMember = await CreateTaskAsync(member, season.Id, household.Worker.Id, ct);
        var onBehalf = await RecordDoneAsync(member, byMember, ct);
        Assert.Equal(HttpStatusCode.OK, onBehalf.StatusCode);

        // Chuyển trạng thái chờ vật tư cũng là tự ghi kết quả nên cũng phải nhận trước.
        var waiting = await member.PostAsJsonAsync(
            $"{TasksPath}/{Id(byOwner)}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.WaitingForSupply, null, null, null, null, null, null, Version(byOwner)),
            FarmTaskTestData.JsonOptions,
            ct);
        await waiting.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskNotAccepted, ct);
    }

    [Fact(DisplayName = "BR-TSK-15: Người khác nhận việc: Nhân công không thấy việc thì NOT_FOUND, Thành viên thấy việc thì FORBIDDEN; hộ khác NOT_FOUND")]
    public async Task Accept_NotCurrentAssignee_NotFoundOrForbidden()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);

        var toMember = await CreateTaskAsync(owner, season.Id, household.Member.Id, ct);
        var toWorker = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);

        var byWorker = await AcceptAsync(factory.CreateClientFor(household.Worker), Id(toMember), ct);
        await byWorker.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);

        var byMember = await AcceptAsync(factory.CreateClientFor(household.Member), Id(toWorker), ct);
        await byMember.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);

        // Chủ hộ không có thao tác nhận việc giao cho người khác.
        var byOwner = await AcceptAsync(owner, Id(toWorker), ct);
        await byOwner.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);

        var otherHousehold = await factory.CreateHouseholdAsync(ct);
        var outsider = await AcceptAsync(factory.CreateClientFor(otherHousehold.Worker), Id(toWorker), ct);
        await outsider.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        Assert.All(
            await db.FarmTaskAssignments.AsNoTracking().ToListAsync(ct),
            a => Assert.Equal(FarmTaskAssignmentStatus.Pending, a.Status));
    }

    [Fact(DisplayName = "BR-TSK-14: Giao lại cho người khác đóng lần cũ, lần mới chờ nhận; người cũ không thao tác được bằng dữ liệu cũ; giao lại cùng người không đổi lần giao")]
    public async Task Update_Reassign_ClosesOldAndOpensNewWithoutInheritingAcceptance()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var worker = factory.CreateClientFor(household.Worker);
        var member = factory.CreateClientFor(household.Member);

        var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);
        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(worker, Id(task), ct)).StatusCode);
        var firstAssignmentId = task.GetProperty("currentAssignment").GetProperty("id").GetGuid();

        // Sửa ghi chú, giữ nguyên người: lần giao giữ nguyên, vẫn Đã nhận.
        var sameAssignee = await UpdateAsync(owner, task, household.Worker.Id, ct, note: "Tưới sáng sớm");
        Assert.Equal(firstAssignmentId, sameAssignee.GetProperty("currentAssignment").GetProperty("id").GetGuid());
        Assert.Equal("Accepted", sameAssignee.GetProperty("currentAssignment").GetProperty("status").GetString());

        // Giao cho Thành viên: lần mới chờ nhận, Nhân công mất quyền xem.
        var toMember = await UpdateAsync(owner, sameAssignee, household.Member.Id, ct);
        Assert.Equal("Pending", toMember.GetProperty("currentAssignment").GetProperty("status").GetString());
        await (await AcceptAsync(worker, Id(task), ct)).AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        await (await RecordDoneAsync(worker, sameAssignee, ct)).AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);

        // Giao lại cho chính Nhân công: lần giao mới, phải nhận lại, không kế thừa lần đã nhận trước.
        var backToWorker = await UpdateAsync(owner, toMember, household.Worker.Id, ct);
        var newAssignment = backToWorker.GetProperty("currentAssignment");
        Assert.Equal("Pending", newAssignment.GetProperty("status").GetString());
        Assert.NotEqual(firstAssignmentId, newAssignment.GetProperty("id").GetGuid());
        await (await RecordDoneAsync(worker, backToWorker, ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskNotAccepted, ct);

        // Thành viên của lần giao đã đóng vẫn xem được việc nhưng không còn là người được giao.
        await (await AcceptAsync(member, Id(task), ct)).AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);

        // Bỏ người thực hiện: lần giao đóng, không còn lần giao đang mở.
        var unassigned = await UpdateAsync(owner, backToWorker, null, ct);
        Assert.Equal(JsonValueKind.Null, unassigned.GetProperty("currentAssignment").ValueKind);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var history = await db.FarmTaskAssignments.AsNoTracking().OrderBy(a => a.CreatedAt).ToListAsync(ct);
        Assert.Equal(
            [household.Worker.Id, household.Member.Id, household.Worker.Id],
            history.Select(a => a.AssigneeId).ToArray());
        Assert.All(history, a => Assert.Equal(FarmTaskAssignmentStatus.Closed, a.Status));
        Assert.All(history, a => Assert.Equal(household.Owner.Id, a.AssignedById));
    }

    [Fact(DisplayName = "BR-TSK-14: Hủy việc, thu hồi phân công đóng lần giao; việc đã xong, đã hủy không nhận được")]
    public async Task CancelAndUnassign_CloseOpenAssignment_AcceptThenInvalidState()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var worker = factory.CreateClientFor(household.Worker);
        var member = factory.CreateClientFor(household.Member);

        var cancelled = await CreateTaskAsync(owner, season.Id, household.Member.Id, ct);
        var cancelResponse = await owner.PostAsJsonAsync(
            $"{TasksPath}/{Id(cancelled)}/cancel",
            new CancelFarmTaskRequest(Version(cancelled)),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);
        await (await AcceptAsync(member, Id(cancelled), ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskInvalidState, ct);

        var done = await CreateTaskAsync(owner, season.Id, household.Member.Id, ct);
        Assert.Equal(HttpStatusCode.OK, (await RecordDoneAsync(owner, done, ct)).StatusCode);
        await (await AcceptAsync(member, Id(done), ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskInvalidState, ct);

        // Thu hồi phân công Nhân công: việc về chưa giao người, lần giao Closed, Nhân công không còn thấy việc.
        var toWorker = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);
        Guid seasonAssignmentId;
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            seasonAssignmentId = await db.SeasonAssignments
                .Where(a => a.SeasonId == season.Id && a.UserId == household.Worker.Id)
                .Select(a => a.Id)
                .SingleAsync(ct);
        }

        var unassign = await owner.PostAsJsonAsync(
            $"/api/season-assignments/{seasonAssignmentId}/unassign",
            new UnassignSeasonAssignmentRequest(Confirmed: true),
            ct);
        Assert.Equal(HttpStatusCode.OK, unassign.StatusCode);
        await (await AcceptAsync(worker, Id(toWorker), ct)).AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);

        await using var check = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        Assert.Null((await check.FarmTasks.AsNoTracking().SingleAsync(t => t.Id == Id(toWorker), ct)).AssigneeId);
        var assignments = await check.FarmTaskAssignments.AsNoTracking().ToListAsync(ct);
        Assert.Equal(3, assignments.Count);
        Assert.All(assignments, a => Assert.Equal(FarmTaskAssignmentStatus.Closed, a.Status));
        Assert.False(await check.FarmTaskAssignments.AnyAsync(a => a.Status == FarmTaskAssignmentStatus.Rejected, ct));
    }

    [Fact(DisplayName = "Bảng trạng thái mùa vụ: nhận việc khi mùa vụ đã chốt trả SEASON_INVALID_STATE; mùa vụ Lên kế hoạch thì nhận được")]
    public async Task Accept_SeasonState_FollowsAllowedStatuses()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct, SeasonStatus.Planned);
        var owner = factory.CreateClientFor(household.Owner);
        var worker = factory.CreateClientFor(household.Worker);

        var planned = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);
        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(worker, Id(planned), ct)).StatusCode);

        var second = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            await db.Seasons.Where(s => s.Id == season.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SeasonStatus.Closed), ct);
        }

        await (await AcceptAsync(worker, Id(second), ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SeasonInvalidState, ct);
    }

    [Fact(DisplayName = "BR-TSK-14: Công việc lặp có lần giao riêng cho từng việc; nhận một lần không ảnh hưởng lần khác")]
    public async Task CreateRecurring_EachTaskHasOwnAssignment()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var worker = factory.CreateClientFor(household.Worker);

        var response = await owner.PostAsJsonAsync(
            TasksPath,
            new CreateFarmTaskRequest(
                season.Id, FarmTaskType.Watering, null, new DateOnly(2027, 1, 1), household.Worker.Id, 30, null, null, 7),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var tasks = (await response.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray().ToList();
        Assert.True(tasks.Count > 1);

        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(worker, Id(tasks[0]), ct)).StatusCode);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var assignments = await db.FarmTaskAssignments.AsNoTracking().ToListAsync(ct);
        Assert.Equal(tasks.Count, assignments.Select(a => a.FarmTaskId).Distinct().Count());
        Assert.Single(assignments, a => a.Status == FarmTaskAssignmentStatus.Accepted);
        Assert.Equal(tasks.Count - 1, assignments.Count(a => a.Status == FarmTaskAssignmentStatus.Pending));
    }

    [Fact(DisplayName = "BR-GEN-12: Hai yêu cầu nhận việc cùng lúc đều thành công, chỉ có một lần giao Đã nhận")]
    public async Task Accept_Concurrent_SingleAcceptedAssignment()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);

        var responses = await Task.WhenAll(
            AcceptAsync(factory.CreateClientFor(household.Worker), Id(task), ct),
            AcceptAsync(factory.CreateClientFor(household.Worker), Id(task), ct));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var assignment = await db.FarmTaskAssignments.AsNoTracking().SingleAsync(ct);
        Assert.Equal(FarmTaskAssignmentStatus.Accepted, assignment.Status);
    }

    [Fact(DisplayName = "BR-USR-14: Nhân công nhận currentAssignment trong phản hồi rút gọn")]
    public async Task Get_Worker_SeesCurrentAssignment()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);

        var response = await factory.CreateClientFor(household.Worker).GetAsync($"{TasksPath}/{Id(task)}", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        Assert.False(data.TryGetProperty("createdByName", out _));
        var assignment = data.GetProperty("currentAssignment");
        Assert.Equal("Pending", assignment.GetProperty("status").GetString());
        Assert.Equal(household.Owner.FullName, assignment.GetProperty("assignedByName").GetString());
    }

    private async Task<(TestHousehold Household, Season Season)> CreateSeasonAsync(
        CancellationToken ct,
        SeasonStatus status = SeasonStatus.InProgress)
    {
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, status, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Member, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);
        return (household, season);
    }

    private static async Task<JsonElement> CreateTaskAsync(
        HttpClient client,
        Guid seasonId,
        Guid? assigneeId,
        CancellationToken ct,
        Guid? supplyId = null)
    {
        var response = await client.PostAsJsonAsync(
            TasksPath,
            new CreateFarmTaskRequest(
                seasonId,
                FarmTaskType.Watering,
                null,
                ScheduledDate,
                assigneeId,
                60,
                null,
                supplyId is { } id ? [new FarmTaskPlannedSupplyInput(id, 5m)] : null),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadJsonAsync(ct)).GetProperty("data");
    }

    private static async Task<JsonElement> UpdateAsync(
        HttpClient client,
        JsonElement task,
        Guid? assigneeId,
        CancellationToken ct,
        string? note = null)
    {
        var response = await client.PutAsJsonAsync(
            $"{TasksPath}/{Id(task)}",
            new UpdateFarmTaskRequest(FarmTaskType.Watering, null, ScheduledDate, assigneeId, 60, note, null, Version(task)),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.ReadJsonAsync(ct)).GetProperty("data");
    }

    private static Task<HttpResponseMessage> AcceptAsync(HttpClient client, Guid taskId, CancellationToken ct) =>
        client.PostAsync($"{TasksPath}/{taskId}/accept", null, ct);

    private static Task<HttpResponseMessage> RecordDoneAsync(HttpClient client, JsonElement task, CancellationToken ct) =>
        client.PostAsJsonAsync(
            $"{TasksPath}/{Id(task)}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.Done, PerformedDate, 30, null, null, null, null, Version(task)),
            FarmTaskTestData.JsonOptions,
            ct);

    private static Guid Id(JsonElement task) => task.GetProperty("id").GetGuid();

    private static uint Version(JsonElement task) => task.GetProperty("version").GetUInt32();
}
