using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.FarmTasks;
using HouseholdFarm.Api.Features.Seasons;
using HouseholdFarm.Api.Tests.Common.Storage;
using HouseholdFarm.Api.Tests.Features.Supplies;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

    [Fact(DisplayName = "BR-TSK-14, BR-TSK-15: Chủ hộ được tự nhận khi giao việc nhưng gọi nhận thủ công bị từ chối FORBIDDEN và không tạo thêm lần giao")]
    public async Task Accept_OwnerSelfAssignedTask_ForbiddenAndNoExtraAssignment()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);

        var toOwner = await CreateTaskAsync(owner, season.Id, household.Owner.Id, ct);
        var initialAssignment = toOwner.GetProperty("currentAssignment");
        Assert.Equal("Accepted", initialAssignment.GetProperty("status").GetString());
        var initialAssignmentId = initialAssignment.GetProperty("id").GetGuid();

        var response = await AcceptAsync(owner, Id(toOwner), ct);
        await response.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var assignments = await db.FarmTaskAssignments
            .AsNoTracking()
            .Where(a => a.FarmTaskId == Id(toOwner))
            .ToListAsync(ct);
        var single = Assert.Single(assignments);
        Assert.Equal(initialAssignmentId, single.Id);
        Assert.Equal(FarmTaskAssignmentStatus.Accepted, single.Status);
    }

    [Fact(DisplayName = "BR-USR-14, BR-GEN-02: Nhân công nhận việc đúng lúc Chủ hộ giao lại cho người khác không bị lộ người nhận mới hay ghi chú mới")]
    public async Task Accept_ReassignedRightAfterCommit_DoesNotLeakNewAssigneeOrNote()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);

        var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);
        const string secretNote = "Ghi chú riêng cho thành viên B sau khi giao lại";

        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var interceptor = new PauseAfterCommitInterceptor(committed, release);

        await using var pausedFactory = new InterceptedApiFactory(factory.Postgres, interceptor);
        using var pausedWorker = pausedFactory.CreateClientFor(household.Worker);

        var acceptTask = AcceptAsync(pausedWorker, Id(task), ct);

        // Chờ giao dịch nhận việc của Nhân công A vừa commit xong, trước khi AcceptAsync trả kết quả.
        await committed.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);

        // Chủ hộ giao lại việc cho Thành viên B và đổi ghi chú.
        var reassigned = await UpdateAsync(owner, task, household.Member.Id, ct, note: secretNote);
        Assert.Equal(household.Member.Id, reassigned.GetProperty("assigneeId").GetGuid());
        Assert.Equal(secretNote, reassigned.GetProperty("note").GetString());

        // Cho yêu cầu nhận việc của A chạy tiếp.
        release.SetResult();
        var acceptResponse = await acceptTask.WaitAsync(TimeSpan.FromSeconds(15), ct);

        if (acceptResponse.StatusCode == HttpStatusCode.OK)
        {
            var body = await acceptResponse.Content.ReadAsStringAsync(ct);
            using var json = JsonDocument.Parse(body);
            AssertNoLeakedValues(json.RootElement, household.Member.Id, household.Member.FullName, secretNote);

            var data = json.RootElement.GetProperty("data");
            Assert.Equal(household.Worker.Id, data.GetProperty("assigneeId").GetGuid());
            Assert.Equal(household.Worker.FullName, data.GetProperty("assigneeName").GetString());
            Assert.NotEqual(secretNote, data.GetProperty("note").GetString());
        }
        else
        {
            await acceptResponse.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        }

        // Sau khi đã mất quyền, A xem lại công việc phải nhận 404 NOT_FOUND.
        var worker = factory.CreateClientFor(household.Worker);
        var getAfter = await worker.GetAsync($"{TasksPath}/{Id(task)}", ct);
        await getAfter.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
    }

    [Fact(DisplayName = "BR-USR-14: Hàm kiểm tra rò rỉ JSON giải mã Unicode phát hiện được cả trường hợp chỉ lộ tên B hoặc chỉ lộ ghi chú mới")]
    public void AssertNoLeakedValues_UnicodeEscapedJson_DetectsNameOnlyOrNoteOnlyLeak()
    {
        var workerId = Guid.CreateVersion7();
        var memberId = Guid.CreateVersion7();
        const string memberName = "Thành viên B";
        const string secretNote = "Ghi chú riêng cho thành viên B sau khi giao lại";

        // JsonSerializer.Serialize mặc định escape ký tự tiếng Việt thành \uXXXX giống phản hồi ASP.NET Core.
        var leakedNameJson = JsonSerializer.Serialize(new
        {
            data = new { assigneeId = workerId, assigneeName = memberName, note = "Ghi chú cũ" },
        });
        using (var doc = JsonDocument.Parse(leakedNameJson))
        {
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
                AssertNoLeakedValues(doc.RootElement, memberId, memberName, secretNote));
        }

        var leakedNoteJson = JsonSerializer.Serialize(new
        {
            data = new { assigneeId = workerId, assigneeName = "Nhân công A", nested = new { note = secretNote } },
        });
        using (var doc = JsonDocument.Parse(leakedNoteJson))
        {
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
                AssertNoLeakedValues(doc.RootElement, memberId, memberName, secretNote));
        }
    }

    private static void AssertNoLeakedValues(
        JsonElement root,
        Guid forbiddenId,
        string forbiddenName,
        string forbiddenNote)
    {
        var decodedStrings = new List<string>();
        CollectJsonStrings(root, decodedStrings);

        var idText = forbiddenId.ToString();
        Assert.All(decodedStrings, value =>
        {
            Assert.DoesNotContain(idText, value, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(forbiddenName, value, StringComparison.Ordinal);
            Assert.DoesNotContain(forbiddenNote, value, StringComparison.Ordinal);
        });
    }

    private static void CollectJsonStrings(JsonElement element, List<string> values)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                if (element.GetString() is { } text)
                {
                    values.Add(text);
                }
                break;
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    CollectJsonStrings(property.Value, values);
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    CollectJsonStrings(item, values);
                }
                break;
        }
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

        var cancelled = await owner.PostAsJsonAsync($"{TasksPath}/{Id(tasks[0])}/cancel",
            new { includeRecurrenceGroup = true, version = Version(tasks[0]) }, ct);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        var notices = await db.Notifications.ToListAsync(ct);
        foreach (var task in tasks)
        {
            var target = notices.Where(n => n.TargetId == Id(task)).ToList();
            AssertRecipients(target, NotificationType.TaskAssigned, household.Worker.Id);
            AssertRecipients(target, NotificationType.TaskCancelled, household.Worker.Id);
        }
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

    [Fact(DisplayName = "TC-29: từ chối sau khi nhận cần lý do, tối đa 5 ảnh, giữ thời điểm nhận và trả về chưa giao")]
    public async Task TC29_RejectAccepted_ValidatesThenStoresEvidence()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var member = factory.CreateClientFor(household.Member);
        var task = await CreateTaskAsync(owner, season.Id, household.Member.Id, ct);
        var accepted = (await (await AcceptAsync(member, Id(task), ct)).ReadJsonAsync(ct)).GetProperty("data");
        var path = $"{TasksPath}/{Id(task)}/reject";
        await (await member.PostAsync(path, Rejection(Version(accepted), "   "), ct))
            .AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
        await (await member.PostAsync(path, Rejection(Version(accepted), "Bận", Enumerable.Repeat(StorageTestFiles.Jpeg(), 6).ToArray()), ct))
            .AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
        var response = await member.PostAsync(path,
            Rejection(Version(accepted), "  Đường ngập  ", StorageTestFiles.Jpeg(), StorageTestFiles.Png()), ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var stored = await db.FarmTasks.SingleAsync(ct);
        Assert.Null(stored.AssigneeId);
        Assert.Equal(FarmTaskStatus.Pending, stored.Status);
        var assignment = await db.FarmTaskAssignments.Include(a => a.Photos).SingleAsync(ct);
        Assert.Equal(FarmTaskAssignmentStatus.Rejected, assignment.Status);
        Assert.NotNull(assignment.RejectedAt);
        Assert.Equal(accepted.GetProperty("currentAssignment").GetProperty("acceptedAt").GetDateTime(), assignment.AcceptedAt);
        Assert.Equal("Đường ngập", assignment.RejectReason);
        Assert.Equal(2, assignment.Photos.Count);
        Assert.Contains(assignment.Photos, p => p.ContentType == "image/png");
        foreach (var photo in assignment.Photos)
        {
            Assert.True(ObjectKeys.IsEvidenceOf(photo.ObjectKey, household.Household.Id, assignment.Id));
            Assert.True(File.Exists(Path.Combine(ApiFactory.StorageRoot, photo.ObjectKey)));
        }
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"{TasksPath}/{Id(task)}", ct)).StatusCode);
        await (await member.PostAsync(path, Rejection(Version(accepted), "Bận"), ct))
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskInvalidState, ct);
    }

    [Fact(DisplayName = "BR-GEN-16: ảnh cuối bị cắt trả lỗi ở photos, giữ lần giao và không lưu ảnh nào")]
    public async Task Reject_TruncatedMultipart_KeepsAssignmentAndStoresNoFiles()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var worker = factory.CreateClientFor(household.Worker);
        var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);
        using var form = Rejection(Version(task), "Bận", StorageTestFiles.Png(), StorageTestFiles.Jpeg());
        using var content = await StorageTestFiles.TruncateMultipartAsync(form, ct);

        var response = await worker.PostAsync($"{TasksPath}/{Id(task)}/reject", content, ct);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.FileInvalid, ct);
        Assert.NotEmpty(problem.GetProperty("errors").GetProperty("photos").EnumerateArray());
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        Assert.Equal(household.Worker.Id, (await db.FarmTasks.SingleAsync(ct)).AssigneeId);
        var assignment = await db.FarmTaskAssignments.SingleAsync(ct);
        Assert.Equal(task.GetProperty("currentAssignment").GetProperty("id").GetGuid(), assignment.Id);
        Assert.Equal(FarmTaskAssignmentStatus.Pending, assignment.Status);
        Assert.Null(assignment.RejectedAt);
        Assert.Null(assignment.RejectReason);
        Assert.False(await db.FarmTaskAssignmentPhotos.AnyAsync(ct));
        Assert.False(await db.Notifications.AnyAsync(n => n.Type == NotificationType.TaskRejected, ct));
        var key = ObjectKeys.ForEvidence(household.Household.Id, assignment.Id, ImageFormat.Png);
        var directory = Path.GetDirectoryName(Path.Combine(ApiFactory.StorageRoot, key))!;
        Assert.False(Directory.Exists(directory) && Directory.EnumerateFiles(directory).Any());
    }

    [Fact(DisplayName = "TC-30: ảnh giả, quá 5 MB và phiên bản cũ không làm mất lần giao hoặc để lại tệp")]
    public async Task TC30_Reject_InvalidEvidenceOrStaleVersion_KeepsAssignment()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var worker = factory.CreateClientFor(household.Worker);
        var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);
        var path = $"{TasksPath}/{Id(task)}/reject";
        await (await owner.PostAsync(path, Rejection(Version(task), "Bận"), ct))
            .AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
        foreach (var file in new[] { StorageTestFiles.Pdf(), StorageTestFiles.Jpeg(5 * 1024 * 1024 + 1) })
        {
            await (await worker.PostAsync(path, Rejection(Version(task), "Bận", file), ct))
                .AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.FileInvalid, ct);
        }
        await (await worker.PostAsync(path, Rejection(Version(task) + 1, "Bận", StorageTestFiles.Jpeg()), ct))
            .AssertProblemAsync(HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict, ct);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var assignment = await db.FarmTaskAssignments.AsNoTracking().SingleAsync(ct);
        Assert.Equal(FarmTaskAssignmentStatus.Pending, assignment.Status);
        Assert.False(await db.FarmTaskAssignmentPhotos.AnyAsync(ct));
        Assert.False(await db.Notifications.AnyAsync(n => n.Type == NotificationType.TaskRejected, ct));
        var key = ObjectKeys.ForEvidence(household.Household.Id, assignment.Id, ImageFormat.Png);
        var directory = Path.GetDirectoryName(Path.Combine(ApiFactory.StorageRoot, key))!;
        Assert.False(Directory.Exists(directory) && Directory.EnumerateFiles(directory).Any());
        Assert.Equal(HttpStatusCode.NoContent, (await worker.PostAsync(path, Rejection(Version(task), "Bận"), ct)).StatusCode);
        await (await worker.GetAsync($"{TasksPath}/{Id(task)}", ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        Assert.Null((await db.FarmTaskAssignments.AsNoTracking().SingleAsync(ct)).AcceptedAt);
    }

    [Fact(DisplayName = "TC-31: chỉ Chủ hộ và người giao còn được phân công xem được ảnh và lịch sử từ chối")]
    public async Task TC31_HistoryAndEvidence_CheckSenderAndCurrentScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var sender = household.MemberWithAllPermissions;
        await TestData.AssignMemberAsync(factory.Postgres, household, season, sender, ct);
        var owner = factory.CreateClientFor(household.Owner);
        var member = factory.CreateClientFor(sender);
        var recipient = factory.CreateClientFor(household.Member);
        var worker = factory.CreateClientFor(household.Worker);
        var task = await CreateTaskAsync(member, season.Id, household.Member.Id, ct);
        var historyPath = $"/api/farm-task-assignments?farmTaskId={Id(task)}";
        var image = StorageTestFiles.Png();
        var reject = await recipient.PostAsync($"{TasksPath}/{Id(task)}/reject",
            Rejection(Version(task), "Đường ngập", image), ct);
        Assert.Equal(HttpStatusCode.NoContent, reject.StatusCode);
        var detail = (await (await owner.GetAsync($"{TasksPath}/{Id(task)}", ct)).ReadJsonAsync(ct)).GetProperty("data");
        await UpdateAsync(owner, detail, household.Worker.Id, ct);

        var all = await HistoryAsync(owner);
        Assert.Equal(2, all.GetArrayLength());
        Assert.Equal(household.Owner.Id, all[0].GetProperty("assignedById").GetGuid());
        Assert.Equal("Pending", all[0].GetProperty("status").GetString());
        var row = Assert.Single((await HistoryAsync(member)).EnumerateArray());
        Assert.Equal(all[1].GetProperty("id").GetGuid(), row.GetProperty("id").GetGuid());
        Assert.Equal(sender.FullName, row.GetProperty("assignedByName").GetString());
        Assert.Equal(household.Member.FullName, row.GetProperty("assigneeName").GetString());
        Assert.Equal("Rejected", row.GetProperty("status").GetString());
        Assert.Equal("Đường ngập", row.GetProperty("rejectReason").GetString());
        Assert.False(row.TryGetProperty("objectKey", out _));
        var photoId = Assert.Single(row.GetProperty("photoIds").EnumerateArray()).GetGuid();
        var photoPath = $"/api/farm-task-assignment-photos/{photoId}/content";
        foreach (var client in new[] { owner, member })
        {
            var response = await client.GetAsync(photoPath, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal(image, await response.Content.ReadAsByteArrayAsync(ct));
            Assert.True(response.Headers.CacheControl?.Private);
            Assert.Contains("Authorization", response.Headers.Vary);
        }

        Assert.Empty((await HistoryAsync(recipient)).EnumerateArray());
        var outsider = factory.CreateClientFor((await factory.CreateHouseholdAsync(ct)).Owner);
        foreach (var client in new[] { worker, outsider })
        {
            await (await client.GetAsync(historyPath, ct)).AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
            await (await client.GetAsync(photoPath, ct)).AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        }
        await (await recipient.GetAsync(photoPath, ct)).AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var assignment = await db.SeasonAssignments.SingleAsync(a => a.UserId == sender.Id && a.SeasonId == season.Id, ct);
        var revoked = await owner.PostAsJsonAsync($"/api/season-assignments/{assignment.Id}/unassign", new { confirmed = true }, ct);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        await (await member.GetAsync(historyPath, ct)).AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        await (await member.GetAsync(photoPath, ct)).AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);

        async Task<JsonElement> HistoryAsync(HttpClient client)
        {
            var response = await client.GetAsync(historyPath, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.ReadJsonAsync(ct)).GetProperty("data");
        }
    }

    [Fact(DisplayName = "BR-TSK-18: Thành viên cùng mùa vụ nhưng không giao việc không thấy lý do và ảnh")]
    public async Task History_UnrelatedMemberInSameSeason_CannotReadEvidence()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var other = household.MemberWithAllPermissions;
        await TestData.AssignMemberAsync(factory.Postgres, household, season, other, ct);
        var task = await CreateTaskAsync(factory.CreateClientFor(household.Owner), season.Id, household.Member.Id, ct);
        var response = await factory.CreateClientFor(household.Member).PostAsync(
            $"{TasksPath}/{Id(task)}/reject", Rejection(Version(task), "Bận", StorageTestFiles.Jpeg()), ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var photo = await db.FarmTaskAssignmentPhotos.SingleAsync(ct);
        var client = factory.CreateClientFor(other);
        var history = await client.GetAsync($"/api/farm-task-assignments?farmTaskId={Id(task)}", ct);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        Assert.Empty((await history.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray());
        await (await client.GetAsync($"/api/farm-task-assignment-photos/{photo.Id}/content", ct))
            .AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
    }

    [Fact(DisplayName = "BR-TSK-17: hai lần gửi đồng thời chỉ lưu đúng một lần từ chối và tối đa 5 ảnh")]
    public async Task Reject_ConcurrentRequests_OnlyOneSetOfPhotos()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var task = await CreateTaskAsync(factory.CreateClientFor(household.Owner), season.Id, household.Member.Id, ct);
        var member = factory.CreateClientFor(household.Member);
        var images = Enumerable.Repeat(StorageTestFiles.WebP(), 5).ToArray();
        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            member.PostAsync($"{TasksPath}/{Id(task)}/reject", Rejection(Version(task), "Bận", images), ct)));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        await Assert.Single(responses, r => r.StatusCode == HttpStatusCode.UnprocessableEntity)
            .AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskInvalidState, ct);
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var photos = await db.FarmTaskAssignmentPhotos.ToListAsync(ct);
        Assert.Equal(5, photos.Count);
        var directory = Path.GetDirectoryName(Path.Combine(ApiFactory.StorageRoot, photos[0].ObjectKey))!;
        Assert.Equal(5, Directory.EnumerateFiles(directory).Count());
    }

    [Fact]
    public async Task TC34_ChangeDateThenReassign_OnlyCurrentAssigneeGetsEachChange()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        await CreateTaskAsync(owner, season.Id, household.Owner.Id, ct);
        var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, ct);
        var changed = await UpdateAsync(owner, task, household.Worker.Id, ct, date: ScheduledDate.AddDays(1));
        var reassigned = await UpdateAsync(owner, changed, household.Member.Id, ct);
        var response = await owner.PostAsJsonAsync($"{TasksPath}/{Id(task)}/cancel",
            new CancelFarmTaskRequest(Version(reassigned)), ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var notices = await db.Notifications.ToListAsync(ct);
        Assert.All(notices, n => Assert.Equal(Id(task), n.TargetId));
        AssertRecipients(notices, NotificationType.TaskAssigned, household.Worker.Id, household.Member.Id);
        AssertRecipients(notices, NotificationType.TaskUpdated, household.Worker.Id);
        AssertRecipients(notices, NotificationType.TaskCancelled, household.Member.Id);
    }

    [Fact]
    public async Task TC29_SeasonAssignmentAndRejection_NotifyAssigneeThenSenderAndOwner()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var recipient = household.MemberWithAllPermissions;
        var assigned = await owner.PostAsJsonAsync("/api/season-assignments",
            new CreateSeasonAssignmentRequest(season.Id, recipient.Id), ct);
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        var sender = factory.CreateClientFor(household.Member);
        var member = factory.CreateClientFor(recipient);
        var task = await CreateTaskAsync(sender, season.Id, recipient.Id, ct);
        var accepted = (await (await AcceptAsync(member, Id(task), ct)).ReadJsonAsync(ct)).GetProperty("data");
        var response = await member.PostAsync($"{TasksPath}/{Id(task)}/reject",
            Rejection(Version(accepted), "Đường ngập", StorageTestFiles.Jpeg(), StorageTestFiles.Png()), ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var notices = await db.Notifications.ToListAsync(ct);
        AssertRecipients(notices, NotificationType.SeasonAssigned, recipient.Id);
        Assert.Equal(season.Id, notices.Single(n => n.Type == NotificationType.SeasonAssigned).TargetId);
        AssertRecipients(notices, NotificationType.TaskAccepted, household.Member.Id, household.Owner.Id);
        AssertRecipients(notices, NotificationType.TaskRejected, household.Member.Id, household.Owner.Id);
        Assert.All(notices, n => Assert.DoesNotContain("Đường ngập", n.Message));
    }

    [Fact]
    public async Task ReassignedByOwner_NotifyOnlyLatestSenderOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var member = factory.CreateClientFor(household.Member);
        var owner = factory.CreateClientFor(household.Owner);
        var worker = factory.CreateClientFor(household.Worker);
        var original = await CreateTaskAsync(member, season.Id, household.Member.Id, ct);
        var task = await UpdateAsync(owner, original, household.Worker.Id, ct);
        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(worker, Id(task), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RecordDoneAsync(worker, task, ct)).StatusCode);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var notices = await db.Notifications.ToListAsync(ct);
        AssertRecipients(notices, NotificationType.TaskAssigned, household.Worker.Id);
        AssertRecipients(notices, NotificationType.TaskAccepted, household.Owner.Id);
        AssertRecipients(notices, NotificationType.TaskCompleted, household.Owner.Id);
        AssertRecipients(notices, NotificationType.TaskUnrecordedSupply);
    }

    [Fact]
    public async Task Complete_WithUnrecordedSupply_NotifiesSenderAndOwnerOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var supply = await SupplyTestData.CreateSupplyAsync(factory.Postgres, household, "VT001", ct);
        var member = factory.CreateClientFor(household.Member);
        var worker = factory.CreateClientFor(household.Worker);
        var task = await CreateTaskAsync(member, season.Id, household.Worker.Id, ct, supply.Id);
        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(worker, Id(task), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(worker, Id(task), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RecordDoneAsync(worker, task, ct)).StatusCode);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var notices = await db.Notifications.ToListAsync(ct);
        AssertRecipients(notices, NotificationType.TaskAccepted, household.Member.Id, household.Owner.Id);
        AssertRecipients(notices, NotificationType.TaskCompleted, household.Member.Id, household.Owner.Id);
        AssertRecipients(notices, NotificationType.TaskUnrecordedSupply, household.Member.Id, household.Owner.Id);
        Assert.All(notices, n => Assert.NotEqual(n.ActorId, n.RecipientId));
    }

    private static void AssertRecipients(IEnumerable<Notification> notices, NotificationType type, params Guid[] expected) =>
        Assert.Equal(expected.Order(), notices.Where(n => n.Type == type).Select(n => n.RecipientId).Order());

    [Fact(DisplayName = "D-57: khôi phục ảnh đại diện, ảnh từ chối của nhiều hộ và ảnh Quản trị không thuộc hộ")]
    public async Task RestoreFiles_RegisteredSources_RestoreOnlyReferencedImagesAcrossHouseholds()
    {
        var ct = TestContext.Current.CancellationToken;
        var root = Directory.CreateTempSubdirectory("farm-restore-");
        try
        {
            var backup = Path.Combine(root.FullName, "backup");
            await using var app = new StorageApiFactory(factory.Postgres, Path.Combine(root.FullName, "original"));
            await using var restored = new StorageApiFactory(factory.Postgres, Path.Combine(root.FullName, "restored"));
            await using var scope = app.Services.CreateAsyncScope();
            var storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
            var command = scope.ServiceProvider.GetRequiredService<FileBackup>();
            var expected = new List<(HttpClient Client, string Path, byte[] Content)>();
            for (var i = 0; i < 2; i++)
            {
                var (household, season) = await CreateSeasonAsync(ct);
                using var owner = app.CreateClientFor(household.Owner);
                using var member = app.CreateClientFor(household.Member);
                var avatar = StorageTestFiles.Png();
                using var upload = new MultipartFormDataContent();
                upload.Add(new ByteArrayContent(avatar), "file", "avatar.png");
                Assert.Equal(HttpStatusCode.OK, (await owner.PutAsync("/api/auth/avatar", upload, ct)).StatusCode);

                var task = await CreateTaskAsync(owner, season.Id, household.Member.Id, ct);
                var photo = StorageTestFiles.Jpeg();
                using var body = Rejection(Version(task), "Bận", photo);
                Assert.Equal(HttpStatusCode.NoContent, (await member.PostAsync($"{TasksPath}/{Id(task)}/reject", body, ct)).StatusCode);
                await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
                var proof = await db.FarmTaskAssignmentPhotos.SingleAsync(ct);
                var reader = restored.CreateClientFor(household.Owner);
                expected.Add((reader, $"/api/avatars/{household.Owner.Id}", avatar));
                expected.Add((reader, $"/api/farm-task-assignment-photos/{proof.Id}/content", photo));
            }

            var admin = await factory.CreateSystemAdminAsync(ct);
            Assert.Null(admin.HouseholdId);
            using var adminClient = app.CreateClientFor(admin);
            var adminAvatar = StorageTestFiles.WebP();
            using var adminUpload = new MultipartFormDataContent();
            adminUpload.Add(new ByteArrayContent(adminAvatar), "file", "admin.webp");
            Assert.Equal(HttpStatusCode.OK, (await adminClient.PutAsync("/api/auth/avatar", adminUpload, ct)).StatusCode);
            expected.Add((restored.CreateClientFor(admin), $"/api/avatars/{admin.Id}", adminAvatar));

            var orphan = ObjectKeys.ForAvatar(Guid.CreateVersion7(), ImageFormat.Png);
            await storage.SaveAsync(orphan, StorageTestFiles.Png(), ct);
            Assert.Equal(6, await command.BackupAsync(backup, ct));
            await using var restoreScope = restored.Services.CreateAsyncScope();
            var restore = restoreScope.ServiceProvider.GetRequiredService<FileBackup>();
            Assert.Equal((5, 1), await restore.RestoreAsync(backup, ct));
            var destination = restoreScope.ServiceProvider.GetRequiredService<IFileStorage>();
            Assert.Null(await destination.ReadAsync(orphan, ct));
            using var outsider = restored.CreateClientFor((await factory.CreateHouseholdAsync(ct)).Owner);
            foreach (var (client, path, content) in expected)
            {
                Assert.Equal(content, await client.GetByteArrayAsync(path, ct));
                await (await outsider.GetAsync(path, ct)).AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
            }

            Assert.Equal((0, 6), await restore.RestoreAsync(backup, ct));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private sealed class StorageApiFactory(PostgresFixture postgres, string root) : ApiFactory(postgres)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:LocalRoot"] = root,
            }));
        }
    }

    private sealed class InterceptedApiFactory(PostgresFixture postgres, IInterceptor interceptor) : ApiFactory(postgres)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
                services.AddDbContext<AppDbContext>((_, options) => options.AddInterceptors(interceptor)));
        }
    }

    private sealed class PauseAfterCommitInterceptor(
        TaskCompletionSource committed,
        TaskCompletionSource release) : DbTransactionInterceptor
    {
        private int _armed = 1;

        public override async Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _armed, 0) == 1)
            {
                committed.TrySetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }

            await base.TransactionCommittedAsync(transaction, eventData, cancellationToken);
        }
    }

    private static MultipartFormDataContent Rejection(uint version, string reason, params byte[][] images)
    {
        var body = new MultipartFormDataContent
        {
            { new StringContent(reason), "reason" },
            { new StringContent(version.ToString()), "version" },
        };
        foreach (var image in images)
        {
            body.Add(new ByteArrayContent(image), "photos", "anh.jpg");
        }
        return body;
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
        string? note = null,
        DateOnly? date = null)
    {
        var response = await client.PutAsJsonAsync(
            $"{TasksPath}/{Id(task)}",
            new UpdateFarmTaskRequest(FarmTaskType.Watering, null, date ?? ScheduledDate, assigneeId, 60, note, null, Version(task)),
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
