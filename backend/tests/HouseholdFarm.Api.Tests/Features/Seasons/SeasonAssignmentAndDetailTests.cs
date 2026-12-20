using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.FarmTasks;
using HouseholdFarm.Api.Features.Seasons;
using HouseholdFarm.Api.Tests.Features.FarmTasks;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace HouseholdFarm.Api.Tests.Features.Seasons;

public class SeasonAssignmentAndDetailTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string SeasonsPath = "/api/seasons";
    private const string AssignmentsPath = "/api/season-assignments";
    private const string NotesPath = "/api/season-notes";

    [Fact(DisplayName = "FR-SEA-08: Chủ hộ bắt đầu mùa vụ chuyển từ Planned sang InProgress")]
    public async Task Start_WhenPlanned_ReturnsInProgress()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Planned, ct);

        var client = factory.CreateClientFor(household.Owner);
        var response = await client.PostAsync($"{SeasonsPath}/{season.Id}/start", null, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal("InProgress", data.GetProperty("status").GetString());

        // Kiểm tra database
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var updated = await db.Seasons.SingleAsync(s => s.Id == season.Id, ct);
        Assert.Equal(SeasonStatus.InProgress, updated.Status);
        Assert.NotNull(updated.StartedAt);
    }

    [Fact(DisplayName = "BR-SEA-10: Bắt đầu mùa vụ không ở trạng thái Planned trả SEASON_INVALID_STATE")]
    public async Task Start_WhenNotPlanned_ReturnsSeasonInvalidState()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        var client = factory.CreateClientFor(household.Owner);
        var response = await client.PostAsync($"{SeasonsPath}/{season.Id}/start", null, ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SeasonInvalidState, ct);
    }

    [Fact(DisplayName = "BR-SEA-03, TC-02: Bắt đầu mùa vụ khi thửa đang có mùa vụ InProgress khác trả SEASON_PLOT_BUSY")]
    public async Task Start_WhenPlotBusy_ReturnsSeasonPlotBusy()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        var season2 = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Planned, ct);

        var client = factory.CreateClientFor(household.Owner);
        var response = await client.PostAsync($"{SeasonsPath}/{season2.Id}/start", null, ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SeasonPlotBusy, ct);
    }

    [Fact(DisplayName = "FR-SEA-12: Xem chi tiết mùa vụ bởi Chủ hộ trả đầy đủ thông tin")]
    public async Task GetDetail_ByOwner_ReturnsFullDetails()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Planned, ct);

        var client = factory.CreateClientFor(household.Owner);
        var response = await client.GetAsync($"{SeasonsPath}/{season.Id}", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal(season.Id, data.GetProperty("id").GetGuid());
        Assert.False(data.GetProperty("isOutOfScope").GetBoolean());
        Assert.True(data.GetProperty("canStart").GetBoolean());
        Assert.True(data.GetProperty("canEdit").GetBoolean());
    }

    [Fact(DisplayName = "BR-USR-13, BR-GEN-02: Thành viên ngoài phạm vi không có quyền Kho/TC xem chi tiết trả NOT_FOUND")]
    public async Task GetDetail_ByMemberOutOfScope_ReturnsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Planned, ct);

        var client = factory.CreateClientFor(household.Member);
        var response = await client.GetAsync($"{SeasonsPath}/{season.Id}", ct);
        await response.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
    }

    [Fact(DisplayName = "FR-SEA-06, BR-USR-10: Chủ hộ phân công Thành viên vào mùa vụ thành công")]
    public async Task Assign_Member_Success()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Planned, ct);

        var client = factory.CreateClientFor(household.Owner);
        var request = new CreateSeasonAssignmentRequest(season.Id, household.Member.Id);
        var response = await client.PostAsJsonAsync(AssignmentsPath, request, ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var data = (await response.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal(season.Id, data.GetProperty("seasonId").GetGuid());
        Assert.Equal(household.Member.Id, data.GetProperty("userId").GetGuid());

        // Đọc lại danh sách phân công
        var listResponse = await client.GetAsync($"{AssignmentsPath}?seasonId={season.Id}", ct);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listData = (await listResponse.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal(1, listData.GetArrayLength());
    }

    [Fact(DisplayName = "BR-USR-10: Phân công Chủ hộ trả VALIDATION_ERROR")]
    public async Task Assign_Owner_ReturnsValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Planned, ct);

        var client = factory.CreateClientFor(household.Owner);
        var request = new CreateSeasonAssignmentRequest(season.Id, household.Owner.Id);
        var response = await client.PostAsJsonAsync(AssignmentsPath, request, ct);
        await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
    }

    [Fact(DisplayName = "BR-USR-12, BR-GEN-14, TC-22: Thu hồi phân công khi còn việc chưa làm cần xác nhận")]
    public async Task Unassign_WithPendingTasks_RequiresConfirmation_ThenSucceeds()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        // Tạo phân công
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var assignment = new SeasonAssignment
        {
            SeasonId = season.Id,
            UserId = household.Member.Id,
        };
        db.SeasonAssignments.Add(assignment);

        // Tạo công việc Pending cho Member này
        var task = new FarmTask
        {
            SeasonId = season.Id,
            AssigneeId = household.Member.Id,
            Type = FarmTaskType.Watering,
            ScheduledDate = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime.AddDays(1)),
            Status = FarmTaskStatus.Pending,
        };
        db.FarmTasks.Add(task);
        await db.SaveChangesAsync(ct);

        var client = factory.CreateClientFor(household.Owner);

        // Lần 1: Chưa confirmed -> trả CONFIRMATION_REQUIRED (422)
        var response1 = await client.PostAsJsonAsync(
            $"{AssignmentsPath}/{assignment.Id}/unassign",
            new UnassignSeasonAssignmentRequest(Confirmed: false),
            ct);
        await response1.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.ConfirmationRequired, ct);

        // Lần 2: Confirmed = true -> thành công, task chuyển về AssigneeId = null
        var response2 = await client.PostAsJsonAsync(
            $"{AssignmentsPath}/{assignment.Id}/unassign",
            new UnassignSeasonAssignmentRequest(Confirmed: true),
            ct);
        Assert.Equal(HttpStatusCode.OK, response2.StatusCode);

        // Kiểm tra database: assignment đã bị xóa, task.AssigneeId = null
        await using var dbCheck = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var assignmentExists = await dbCheck.SeasonAssignments.AnyAsync(a => a.Id == assignment.Id, ct);
        Assert.False(assignmentExists);

        var updatedTask = await dbCheck.FarmTasks.SingleAsync(t => t.Id == task.Id, ct);
        Assert.Null(updatedTask.AssigneeId);
    }

    [Fact(DisplayName = "FR-SEA-13, BR-SEA-11: Tạo và cập nhật ghi chú kinh nghiệm")]
    public async Task Notes_CreateAndUpdate_Success()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        var clientOwner = factory.CreateClientFor(household.Owner);

        // Tạo ghi chú
        var createRequest = new CreateSeasonNoteRequest(season.Id, "Kinh nghiệm bón phân đợt 1");
        var createResponse = await clientOwner.PostAsJsonAsync(NotesPath, createRequest, ct);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var noteData = (await createResponse.ReadJsonAsync(ct)).GetProperty("data");
        var noteId = noteData.GetProperty("id").GetGuid();
        var version = noteData.GetProperty("version").GetUInt32();
        Assert.Equal("Kinh nghiệm bón phân đợt 1", noteData.GetProperty("content").GetString());
        Assert.True(noteData.GetProperty("canEdit").GetBoolean());

        // Sửa ghi chú bởi chính người tạo
        var updateRequest = new UpdateSeasonNoteRequest("Kinh nghiệm bón phân đợt 1 - cập nhật liều lượng", version);
        var updateResponse = await clientOwner.PutAsJsonAsync($"{NotesPath}/{noteId}", updateRequest, ct);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updatedData = (await updateResponse.ReadJsonAsync(ct)).GetProperty("data");
        Assert.Equal("Kinh nghiệm bón phân đợt 1 - cập nhật liều lượng", updatedData.GetProperty("content").GetString());
    }

    [Fact(DisplayName = "BR-SEA-11: Sửa ghi chú của người khác trả FORBIDDEN")]
    public async Task Notes_UpdateByOtherUser_ReturnsForbidden()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        // Phân công Member vào mùa vụ
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        db.SeasonAssignments.Add(new SeasonAssignment { SeasonId = season.Id, UserId = household.Member.Id });
        await db.SaveChangesAsync(ct);

        var clientOwner = factory.CreateClientFor(household.Owner);
        var clientMember = factory.CreateClientFor(household.Member);

        // Owner tạo ghi chú
        var createResponse = await clientOwner.PostAsJsonAsync(
            NotesPath,
            new CreateSeasonNoteRequest(season.Id, "Ghi chú của Chủ hộ"),
            ct);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var noteData = (await createResponse.ReadJsonAsync(ct)).GetProperty("data");
        var noteId = noteData.GetProperty("id").GetGuid();
        var version = noteData.GetProperty("version").GetUInt32();

        // Member cố sửa ghi chú của Owner -> FORBIDDEN (403)
        var updateResponse = await clientMember.PutAsJsonAsync(
            $"{NotesPath}/{noteId}",
            new UpdateSeasonNoteRequest("Member cố sửa", version),
            ct);
        await updateResponse.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);
    }

    [Fact(DisplayName = "BR-USR-10: Phân công người bị khóa trả VALIDATION_ERROR")]
    public async Task Assign_LockedUser_ReturnsValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Planned, ct);

        // Khóa tài khoản Member
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var member = await db.Users.SingleAsync(u => u.Id == household.Member.Id, ct);
        member.IsLocked = true;
        await db.SaveChangesAsync(ct);

        var client = factory.CreateClientFor(household.Owner);
        var request = new CreateSeasonAssignmentRequest(season.Id, household.Member.Id);
        var response = await client.PostAsJsonAsync(AssignmentsPath, request, ct);
        await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
    }

    [Fact(DisplayName = "FR-SEA-06: Phân công người đã được phân công rồi trả VALIDATION_ERROR")]
    public async Task Assign_AlreadyAssigned_ReturnsValidationError()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Planned, ct);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        db.SeasonAssignments.Add(new SeasonAssignment { SeasonId = season.Id, UserId = household.Member.Id });
        await db.SaveChangesAsync(ct);

        var client = factory.CreateClientFor(household.Owner);
        var request = new CreateSeasonAssignmentRequest(season.Id, household.Member.Id);
        var response = await client.PostAsJsonAsync(AssignmentsPath, request, ct);
        await response.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
    }

    [Fact(DisplayName = "BR-USR-11: Phân công khi mùa vụ Closed trả SEASON_INVALID_STATE")]
    public async Task Assign_WhenSeasonClosed_ReturnsSeasonInvalidState()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Closed, ct);

        var client = factory.CreateClientFor(household.Owner);
        var request = new CreateSeasonAssignmentRequest(season.Id, household.Member.Id);
        var response = await client.PostAsJsonAsync(AssignmentsPath, request, ct);
        await response.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.SeasonInvalidState, ct);
    }

    [Fact(DisplayName = "FR-SEA-06: Thu hồi phân công người không có việc chưa làm thành công ngay")]
    public async Task Unassign_NoPendingTasks_SucceedsImmediately()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var assignment = new SeasonAssignment { SeasonId = season.Id, UserId = household.Member.Id };
        db.SeasonAssignments.Add(assignment);
        await db.SaveChangesAsync(ct);

        var client = factory.CreateClientFor(household.Owner);
        var response = await client.PostAsJsonAsync(
            $"{AssignmentsPath}/{assignment.Id}/unassign",
            new UnassignSeasonAssignmentRequest(Confirmed: false),
            ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var dbCheck = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        Assert.False(await dbCheck.SeasonAssignments.AnyAsync(a => a.Id == assignment.Id, ct));
    }

    [Fact(DisplayName = "BR-GEN-02, BR-USR-14: Nhân công xem chi tiết mùa vụ trả NOT_FOUND")]
    public async Task GetDetail_ByWorker_ReturnsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        var client = factory.CreateClientFor(household.Worker);
        var response = await client.GetAsync($"{SeasonsPath}/{season.Id}", ct);
        await response.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
    }

    [Fact(DisplayName = "BR-USR-13: Thành viên không có quyền TC không nhận trường financialSummary trong JSON")]
    public async Task GetDetail_MemberWithoutFinance_OmitsFinancialSummary()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        // Phân công Member vào mùa vụ
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        db.SeasonAssignments.Add(new SeasonAssignment { SeasonId = season.Id, UserId = household.Member.Id });
        await db.SaveChangesAsync(ct);

        var client = factory.CreateClientFor(household.Member);
        var response = await client.GetAsync($"{SeasonsPath}/{season.Id}", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.ReadJsonAsync(ct);
        var data = json.GetProperty("data");
        Assert.False(data.TryGetProperty("financialSummary", out _));
    }

    [Fact(DisplayName = "BR-GEN-02, BR-USR-14: Nhân công xem ghi chú kinh nghiệm trả NOT_FOUND")]
    public async Task Notes_ByWorker_ReturnsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        var client = factory.CreateClientFor(household.Worker);
        var response = await client.GetAsync($"{NotesPath}?seasonId={season.Id}", ct);
        await response.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
    }

    [Fact(DisplayName = "BR-SEA-11: Thêm ghi chú kinh nghiệm khi mùa vụ Closed thành công")]
    public async Task Notes_WhenSeasonClosed_Success()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.Closed, ct);

        var client = factory.CreateClientFor(household.Owner);
        var request = new CreateSeasonNoteRequest(season.Id, "Đúc kết kinh nghiệm sau khi chốt mùa");
        var response = await client.PostAsJsonAsync(NotesPath, request, ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact(DisplayName = "BR-SEA-11, BR-USR-13: Thành viên bị thu hồi phân công không sửa được ghi chú cũ")]
    public async Task Notes_Update_WhenUnassigned_ReturnsNotFound()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);

        // Tạo ghi chú của Member
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var note = new SeasonNote
        {
            SeasonId = season.Id,
            Content = "Ghi chú ban đầu của member",
            CreatedById = household.Member.Id,
        };
        db.SeasonNotes.Add(note);
        await db.SaveChangesAsync(ct);

        // Member không còn được phân công vào season này
        var clientMember = factory.CreateClientFor(household.Member);
        var response = await clientMember.PutAsJsonAsync(
            $"{NotesPath}/{note.Id}",
            new UpdateSeasonNoteRequest("Member cố sửa khi đã bị unassign", note.Version),
            ct);
        await response.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
    }

    [Fact(DisplayName = "FR-HH-11: Chủ hộ xem danh sách mùa vụ Planned và InProgress được phân công của một thành viên")]
    public async Task GetAssignmentsByUser_OwnerSeesPlannedAndInProgressOnly_NonOwnerForbidden()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var otherHousehold = await factory.CreateHouseholdAsync(ct);

        var plot1 = await TestData.CreatePlotAsync(factory.Postgres, household, "TD011", ct);
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            var entity = await db.Plots.SingleAsync(p => p.Id == plot1.Id, ct);
            entity.LocationDescription = "Bãi bồi ven sông";
            await db.SaveChangesAsync(ct);
        }

        var plot2 = await TestData.CreatePlotAsync(factory.Postgres, household, "TD012", ct);
        var plot3 = await TestData.CreatePlotAsync(factory.Postgres, household, "TD013", ct);

        var seasonInProgress = await TestData.CreateSeasonAsync(factory.Postgres, household, plot1, SeasonStatus.InProgress, ct);
        var seasonPlanned = await TestData.CreateSeasonAsync(factory.Postgres, household, plot2, SeasonStatus.Planned, ct);
        var seasonClosed = await TestData.CreateSeasonAsync(factory.Postgres, household, plot3, SeasonStatus.Closed, ct);

        await TestData.AssignMemberAsync(factory.Postgres, household, seasonInProgress, household.Member, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, seasonPlanned, household.Member, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, seasonClosed, household.Member, ct);

        var ownerClient = factory.CreateClientFor(household.Owner);
        var response = await ownerClient.GetAsync($"{AssignmentsPath}?userId={household.Member.Id}", ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = (await response.ReadJsonAsync(ct)).GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal(seasonInProgress.Id, items[0].GetProperty("seasonId").GetGuid());
        Assert.Equal("InProgress", items[0].GetProperty("status").GetString());
        Assert.Equal("Bãi bồi ven sông", items[0].GetProperty("plotLocationDescription").GetString());
        Assert.Equal(seasonPlanned.Id, items[1].GetProperty("seasonId").GetGuid());
        Assert.Equal("Planned", items[1].GetProperty("status").GetString());

        // Thành viên hộ và Nhân công gọi -> FORBIDDEN
        var memberClient = factory.CreateClientFor(household.Member);
        var memberRes = await memberClient.GetAsync($"{AssignmentsPath}?userId={household.Member.Id}", ct);
        await memberRes.AssertProblemAsync(HttpStatusCode.Forbidden, ErrorCodes.Forbidden, ct);

        // User thuộc hộ khác -> NOT_FOUND
        var otherUserRes = await ownerClient.GetAsync($"{AssignmentsPath}?userId={otherHousehold.Member.Id}", ct);
        await otherUserRes.AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);

        // Thiếu cả seasonId lẫn userId -> VALIDATION_ERROR
        var missingRes = await ownerClient.GetAsync(AssignmentsPath, ct);
        await missingRes.AssertProblemAsync(HttpStatusCode.BadRequest, ErrorCodes.ValidationError, ct);
    }

    [Fact(DisplayName = "BR-USR-12, BR-GEN-14: Thu hồi khi còn việc chưa làm phải xác nhận; sau xác nhận chỉ bỏ người ở Pending/WaitingForSupply, giữ Done")]
    public async Task Unassign_WithPendingWaitingAndDoneTasks_RequiresConfirmationAndKeepsDoneAssignee()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD020", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);

        Guid seasonAssignmentId;
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            seasonAssignmentId = await db.SeasonAssignments
                .Where(a => a.SeasonId == season.Id && a.UserId == household.Worker.Id)
                .Select(a => a.Id)
                .SingleAsync(ct);
        }

        var owner = factory.CreateClientFor(household.Owner);
        var pendingTask = await CreateTaskAsync(owner, season.Id, household.Worker.Id, new DateOnly(2026, 11, 20), ct);
        var waitingTask = await CreateTaskAsync(owner, season.Id, household.Worker.Id, new DateOnly(2026, 11, 21), ct);
        var doneTask = await CreateTaskAsync(owner, season.Id, household.Worker.Id, new DateOnly(2026, 11, 19), ct);

        // Chuyển 1 việc sang WaitingForSupply, 1 việc sang Done (Chủ hộ ghi thay).
        var waitingRes = await owner.PostAsJsonAsync(
            $"/api/farm-tasks/{waitingTask.GetProperty("id").GetGuid()}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.WaitingForSupply, null, null, null, null, null, null, waitingTask.GetProperty("version").GetUInt32()),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, waitingRes.StatusCode);

        var doneRes = await owner.PostAsJsonAsync(
            $"/api/farm-tasks/{doneTask.GetProperty("id").GetGuid()}/record-result",
            new RecordFarmTaskResultRequest(FarmTaskStatus.Done, new DateOnly(2026, 11, 19), 30, null, null, null, null, doneTask.GetProperty("version").GetUInt32()),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, doneRes.StatusCode);

        // Chưa xác nhận -> CONFIRMATION_REQUIRED với đúng 2 công việc ảnh hưởng.
        var unconfirmed = await owner.PostAsJsonAsync(
            $"{AssignmentsPath}/{seasonAssignmentId}/unassign",
            new UnassignSeasonAssignmentRequest(Confirmed: false),
            ct);
        var problem = await unconfirmed.AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.ConfirmationRequired, ct);
        Assert.Equal(2, problem.GetProperty("details").GetProperty("items").GetArrayLength());

        // Đã xác nhận -> bỏ người ở Pending và WaitingForSupply, giữ nguyên người ở Done.
        var confirmed = await owner.PostAsJsonAsync(
            $"{AssignmentsPath}/{seasonAssignmentId}/unassign",
            new UnassignSeasonAssignmentRequest(Confirmed: true),
            ct);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);

        await using var check = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        Assert.False(await check.SeasonAssignments.AnyAsync(a => a.Id == seasonAssignmentId, ct));

        var pendingSaved = await check.FarmTasks.AsNoTracking().SingleAsync(t => t.Id == pendingTask.GetProperty("id").GetGuid(), ct);
        var waitingSaved = await check.FarmTasks.AsNoTracking().SingleAsync(t => t.Id == waitingTask.GetProperty("id").GetGuid(), ct);
        var doneSaved = await check.FarmTasks.AsNoTracking().SingleAsync(t => t.Id == doneTask.GetProperty("id").GetGuid(), ct);
        Assert.Null(pendingSaved.AssigneeId);
        Assert.Null(waitingSaved.AssigneeId);
        Assert.Equal(household.Worker.Id, doneSaved.AssigneeId);

        var openAssignments = await check.FarmTaskAssignments.AsNoTracking()
            .Where(a => a.Status == FarmTaskAssignmentStatus.Pending || a.Status == FarmTaskAssignmentStatus.Accepted)
            .ToListAsync(ct);
        Assert.Empty(openAssignments);
    }

    [Fact(DisplayName = "BR-USR-12, BR-TSK-14, BR-GEN-12: Thu hồi A sau khi giao lại cho B hoàn tất không xóa B và không đóng lần giao của B")]
    public async Task Unassign_ReassignedToBBeforeLock_PreservesBAndOpenAssignment()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD021", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Member, ct);

        Guid workerAssignmentId;
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            workerAssignmentId = await db.SeasonAssignments
                .Where(a => a.SeasonId == season.Id && a.UserId == household.Worker.Id)
                .Select(a => a.Id)
                .SingleAsync(ct);
        }

        var owner = factory.CreateClientFor(household.Owner);
        var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, new DateOnly(2026, 11, 20), ct);
        var taskId = task.GetProperty("id").GetGuid();

        var hit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Dừng ngay sau khi UnassignAsync đọc season_assignments (trước khi lấy khóa mùa vụ).
        var interceptor = new PauseAfterQueryInterceptor("FROM season_assignments", hit, release);
        await using var pausedFactory = new InterceptedSeasonApiFactory(factory.Postgres, interceptor);
        using var pausedOwner = pausedFactory.CreateClientFor(household.Owner);

        var unassignTask = pausedOwner.PostAsJsonAsync(
            $"{AssignmentsPath}/{workerAssignmentId}/unassign",
            new UnassignSeasonAssignmentRequest(Confirmed: true),
            ct);

        await hit.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);

        // Phiên 2 giao lại công việc sang Thành viên B và lưu xong.
        var reassignRes = await owner.PutAsJsonAsync(
            $"/api/farm-tasks/{taskId}",
            new UpdateFarmTaskRequest(
                FarmTaskType.Watering, null, new DateOnly(2026, 11, 20),
                household.Member.Id, 60, null, null, task.GetProperty("version").GetUInt32()),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.OK, reassignRes.StatusCode);

        release.SetResult();
        var unassignRes = await unassignTask.WaitAsync(TimeSpan.FromSeconds(15), ct);
        Assert.Equal(HttpStatusCode.OK, unassignRes.StatusCode);

        await using var check = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var savedTask = await check.FarmTasks.AsNoTracking().SingleAsync(t => t.Id == taskId, ct);
        Assert.Equal(household.Member.Id, savedTask.AssigneeId);

        var openAssignments = await check.FarmTaskAssignments.AsNoTracking()
            .Where(a => a.FarmTaskId == taskId
                        && (a.Status == FarmTaskAssignmentStatus.Pending || a.Status == FarmTaskAssignmentStatus.Accepted))
            .ToListAsync(ct);
        var openOfB = Assert.Single(openAssignments);
        Assert.Equal(household.Member.Id, openOfB.AssigneeId);
    }

    [Fact(DisplayName = "BR-USR-12, BR-GEN-11, BR-GEN-12: Thu hồi A đang chạy cùng lúc giao lại B không bao giờ làm mất B bằng hai lần lưu thành công")]
    public async Task Unassign_ConcurrentWithReassignAfterTaskRead_NoLostAssignee()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD022", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Member, ct);

        Guid workerAssignmentId;
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            workerAssignmentId = await db.SeasonAssignments
                .Where(a => a.SeasonId == season.Id && a.UserId == household.Worker.Id)
                .Select(a => a.Id)
                .SingleAsync(ct);
        }

        var owner = factory.CreateClientFor(household.Owner);
        var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, new DateOnly(2026, 11, 20), ct);
        var taskId = task.GetProperty("id").GetGuid();

        var hit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Dừng ngay sau khi UnassignAsync truy vấn farm_tasks.
        var interceptor = new PauseAfterQueryInterceptor("FROM farm_tasks", hit, release);
        await using var pausedFactory = new InterceptedSeasonApiFactory(factory.Postgres, interceptor);
        using var pausedOwner = pausedFactory.CreateClientFor(household.Owner);

        var unassignTask = pausedOwner.PostAsJsonAsync(
            $"{AssignmentsPath}/{workerAssignmentId}/unassign",
            new UnassignSeasonAssignmentRequest(Confirmed: true),
            ct);

        await hit.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);

        // Phiên 2 gửi yêu cầu giao lại cho B song song.
        var reassignTask = owner.PutAsJsonAsync(
            $"/api/farm-tasks/{taskId}",
            new UpdateFarmTaskRequest(
                FarmTaskType.Watering, null, new DateOnly(2026, 11, 20),
                household.Member.Id, 60, null, null, task.GetProperty("version").GetUInt32()),
            FarmTaskTestData.JsonOptions,
            ct);

        // Chờ PostgreSQL xác nhận phiên giao lại đang bị chặn trên khóa mùa vụ hoặc yêu cầu giao lại đã kết thúc.
        var blockedOnSeasonLock = false;
        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (reassignTask.IsCompleted)
            {
                break;
            }

            await using var probe = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
            var blockedCount = await probe.Database
                .SqlQueryRaw<int>(
                    """
                    SELECT COUNT(*)::int AS "Value"
                    FROM pg_stat_activity
                    WHERE datname = current_database()
                      AND pid <> pg_backend_pid()
                      AND wait_event_type = 'Lock'
                      AND COALESCE(array_length(pg_blocking_pids(pid), 1), 0) > 0
                      AND query ILIKE '%seasons%'
                    """)
                .SingleAsync(ct);

            if (blockedCount > 0)
            {
                blockedOnSeasonLock = true;
                break;
            }

            await Task.Delay(25, ct);
        }

        if (!blockedOnSeasonLock && !reassignTask.IsCompleted)
        {
            release.TrySetResult();
            Assert.Fail("Hết thời gian chờ nhưng phiên giao lại chưa chạm khóa mùa vụ và cũng chưa kết thúc.");
        }

        release.SetResult();

        var unassignRes = await unassignTask.WaitAsync(TimeSpan.FromSeconds(15), ct);
        var reassignRes = await reassignTask.WaitAsync(TimeSpan.FromSeconds(15), ct);

        Assert.Equal(HttpStatusCode.OK, unassignRes.StatusCode);

        await using var check = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        var savedTask = await check.FarmTasks.AsNoTracking().SingleAsync(t => t.Id == taskId, ct);
        var openAssignments = await check.FarmTaskAssignments.AsNoTracking()
            .Where(a => a.FarmTaskId == taskId
                        && (a.Status == FarmTaskAssignmentStatus.Pending || a.Status == FarmTaskAssignmentStatus.Accepted))
            .ToListAsync(ct);

        if (blockedOnSeasonLock)
        {
            // Thu hồi giữ khóa mùa vụ trước -> giao lại bằng version cũ bắt buộc nhận 409 CONCURRENCY_CONFLICT.
            await reassignRes.AssertProblemAsync(HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict, ct);
            Assert.Null(savedTask.AssigneeId);
            Assert.Empty(openAssignments);
        }
        else if (reassignRes.StatusCode == HttpStatusCode.OK)
        {
            // Nếu giao B thành công trước thì B vẫn phải là người thực hiện và lần giao của B còn mở.
            Assert.Equal(household.Member.Id, savedTask.AssigneeId);
            var open = Assert.Single(openAssignments);
            Assert.Equal(household.Member.Id, open.AssigneeId);
        }
        else
        {
            await reassignRes.AssertProblemAsync(HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict, ct);
            Assert.Null(savedTask.AssigneeId);
            Assert.Empty(openAssignments);
        }
    }

    [Fact(DisplayName = "BR-USR-12, BR-TSK-14: Thu hồi đồng thời với nhận, từ chối và hoàn thành không để lại lần giao mồ côi")]
    public async Task Unassign_ConcurrentWithAcceptRejectAndComplete_NoOrphanedAssignments()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var owner = factory.CreateClientFor(household.Owner);
        var worker = factory.CreateClientFor(household.Worker);

        // 3 mùa vụ độc lập để thử 3 thao tác đồng thời: nhận, từ chối, hoàn thành.
        var plots = new[]
        {
            await TestData.CreatePlotAsync(factory.Postgres, household, "TD023", ct),
            await TestData.CreatePlotAsync(factory.Postgres, household, "TD024", ct),
            await TestData.CreatePlotAsync(factory.Postgres, household, "TD025", ct),
        };

        var scenarios = new List<(Season Season, Guid AssignmentId, System.Text.Json.JsonElement Task)>();
        foreach (var plot in plots)
        {
            var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
            await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);
            Guid assignId;
            await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
            {
                assignId = await db.SeasonAssignments
                    .Where(a => a.SeasonId == season.Id && a.UserId == household.Worker.Id)
                    .Select(a => a.Id)
                    .SingleAsync(ct);
            }

            var task = await CreateTaskAsync(owner, season.Id, household.Worker.Id, new DateOnly(2026, 11, 20), ct);
            scenarios.Add((season, assignId, task));
        }

        // Kịch bản 1: Thu hồi || Nhận việc
        var s0 = scenarios[0];
        var t0Id = s0.Task.GetProperty("id").GetGuid();
        var r0 = await Task.WhenAll(
            owner.PostAsJsonAsync($"{AssignmentsPath}/{s0.AssignmentId}/unassign", new UnassignSeasonAssignmentRequest(Confirmed: true), ct),
            worker.PostAsync($"/api/farm-tasks/{t0Id}/accept", null, ct));
        Assert.Equal(HttpStatusCode.OK, r0[0].StatusCode);
        if (r0[1].StatusCode != HttpStatusCode.OK)
        {
            await r0[1].AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        }

        // Kịch bản 2: Thu hồi || Từ chối việc
        var s1 = scenarios[1];
        var t1Id = s1.Task.GetProperty("id").GetGuid();
        using var rejectBody = new MultipartFormDataContent
        {
            { new StringContent("Bận đột xuất"), "reason" },
            { new StringContent(s1.Task.GetProperty("version").GetUInt32().ToString()), "version" },
        };
        var r1 = await Task.WhenAll(
            owner.PostAsJsonAsync($"{AssignmentsPath}/{s1.AssignmentId}/unassign", new UnassignSeasonAssignmentRequest(Confirmed: true), ct),
            worker.PostAsync($"/api/farm-tasks/{t1Id}/reject", rejectBody, ct));
        Assert.Equal(HttpStatusCode.OK, r1[0].StatusCode);
        if (r1[1].StatusCode == HttpStatusCode.NotFound)
        {
            await r1[1].AssertProblemAsync(HttpStatusCode.NotFound, ErrorCodes.NotFound, ct);
        }
        else if (r1[1].StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            await r1[1].AssertProblemAsync(HttpStatusCode.UnprocessableEntity, ErrorCodes.TaskInvalidState, ct);
        }
        else if (r1[1].StatusCode == HttpStatusCode.Conflict)
        {
            await r1[1].AssertProblemAsync(HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict, ct);
        }
        else
        {
            Assert.Equal(HttpStatusCode.NoContent, r1[1].StatusCode);
        }

        // Kịch bản 3: Thu hồi || Hoàn thành việc (Chủ hộ ghi thay)
        var s2 = scenarios[2];
        var t2Id = s2.Task.GetProperty("id").GetGuid();
        var r2 = await Task.WhenAll(
            owner.PostAsJsonAsync($"{AssignmentsPath}/{s2.AssignmentId}/unassign", new UnassignSeasonAssignmentRequest(Confirmed: true), ct),
            owner.PostAsJsonAsync(
                $"/api/farm-tasks/{t2Id}/record-result",
                new RecordFarmTaskResultRequest(FarmTaskStatus.Done, new DateOnly(2026, 11, 20), 30, null, null, null, null, s2.Task.GetProperty("version").GetUInt32()),
                FarmTaskTestData.JsonOptions,
                ct));
        Assert.Equal(HttpStatusCode.OK, r2[0].StatusCode);
        if (r2[1].StatusCode != HttpStatusCode.OK)
        {
            await r2[1].AssertProblemAsync(HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict, ct);
        }

        // Đối chiếu dữ liệu từng cặp theo đúng kết quả phản hồi: không còn lần giao mở và không ghi dở dữ liệu.
        await using var check = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        foreach (var (_, assignId, _) in scenarios)
        {
            Assert.False(await check.SeasonAssignments.AnyAsync(a => a.Id == assignId, ct));
        }

        // Cặp 1: Sau thu hồi, việc Pending phải có AssigneeId = null và không còn lần giao mở.
        var saved0 = await check.FarmTasks.AsNoTracking().SingleAsync(t => t.Id == t0Id, ct);
        Assert.Equal(FarmTaskStatus.Pending, saved0.Status);
        Assert.Null(saved0.AssigneeId);
        Assert.Empty(await check.FarmTaskAssignments.AsNoTracking()
            .Where(a => a.FarmTaskId == t0Id
                        && (a.Status == FarmTaskAssignmentStatus.Pending || a.Status == FarmTaskAssignmentStatus.Accepted))
            .ToListAsync(ct));

        // Cặp 2: Việc Pending có AssigneeId = null, không còn lần giao mở; nếu từ chối thất bại thì không ghi dở RejectReason.
        var saved1 = await check.FarmTasks.AsNoTracking().SingleAsync(t => t.Id == t1Id, ct);
        Assert.Equal(FarmTaskStatus.Pending, saved1.Status);
        Assert.Null(saved1.AssigneeId);
        var assignments1 = await check.FarmTaskAssignments.AsNoTracking()
            .Where(a => a.FarmTaskId == t1Id)
            .ToListAsync(ct);
        Assert.DoesNotContain(assignments1, a => a.Status is FarmTaskAssignmentStatus.Pending or FarmTaskAssignmentStatus.Accepted);
        var single1 = Assert.Single(assignments1);
        if (r1[1].StatusCode == HttpStatusCode.NoContent)
        {
            Assert.Equal(FarmTaskAssignmentStatus.Rejected, single1.Status);
            Assert.Equal("Bận đột xuất", single1.RejectReason);
        }
        else
        {
            Assert.Equal(FarmTaskAssignmentStatus.Closed, single1.Status);
            Assert.Null(single1.RejectReason);
            Assert.Null(single1.RejectedAt);
        }

        // Cặp 3: Hoàn thành trước -> Done và giữ A; thu hồi trước -> Pending, AssigneeId = null, CompletedAt = null. Cả hai đều không còn lần giao mở.
        var saved2 = await check.FarmTasks.AsNoTracking().SingleAsync(t => t.Id == t2Id, ct);
        if (r2[1].StatusCode == HttpStatusCode.OK)
        {
            Assert.Equal(FarmTaskStatus.Done, saved2.Status);
            Assert.Equal(household.Worker.Id, saved2.AssigneeId);
            Assert.NotNull(saved2.CompletedAt);
        }
        else
        {
            Assert.Equal(FarmTaskStatus.Pending, saved2.Status);
            Assert.Null(saved2.AssigneeId);
            Assert.Null(saved2.CompletedAt);
        }

        Assert.Empty(await check.FarmTaskAssignments.AsNoTracking()
            .Where(a => a.FarmTaskId == t2Id
                        && (a.Status == FarmTaskAssignmentStatus.Pending || a.Status == FarmTaskAssignmentStatus.Accepted))
            .ToListAsync(ct));
    }

    private static async Task<System.Text.Json.JsonElement> CreateTaskAsync(
        HttpClient client,
        Guid seasonId,
        Guid? assigneeId,
        DateOnly scheduledDate,
        CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync(
            "/api/farm-tasks",
            new CreateFarmTaskRequest(seasonId, FarmTaskType.Watering, null, scheduledDate, assigneeId, 60, null, null),
            FarmTaskTestData.JsonOptions,
            ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadJsonAsync(ct)).GetProperty("data");
    }

    private sealed class InterceptedSeasonApiFactory(PostgresFixture postgres, IInterceptor interceptor) : ApiFactory(postgres)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
                services.AddDbContext<AppDbContext>((_, options) => options.AddInterceptors(interceptor)));
        }
    }

    private sealed class PauseAfterQueryInterceptor(
        string sqlFragment,
        TaskCompletionSource hit,
        TaskCompletionSource release) : DbCommandInterceptor
    {
        private int _armed = 1;

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains(sqlFragment, StringComparison.OrdinalIgnoreCase)
                && Interlocked.Exchange(ref _armed, 0) == 1)
            {
                hit.TrySetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }

            return await base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }
    }
}
