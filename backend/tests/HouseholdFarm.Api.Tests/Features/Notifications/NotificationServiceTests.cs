using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Notifications;
using HouseholdFarm.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Tests.Features.Notifications;

/// <summary>
/// Kiểm thử tạo thông báo theo thao tác: người nhận theo BR-NTF-03, loại người làm thao tác, tài khoản khóa, gộp trùng,
/// chống lặp và cùng giao dịch với thao tác (FR-NTF-03, BR-NTF-02, BR-NTF-04).
/// </summary>
public class NotificationServiceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Message = "Được giao việc Bón phân, ngày 18/12/2026.";
    private static readonly DateTime ReadAt = new(2026, 12, 17, 3, 0, 0, DateTimeKind.Utc);

    [Fact(DisplayName = "BR-NTF-03: Giao việc báo người được giao; người làm thao tác không tự nhận dù có tên trong nhóm")]
    public async Task Notify_NamedUsers_SkipsActor()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var targetId = Guid.CreateVersion7();

        var recipients = await NotifyAsync(
            household.Owner,
            new NotificationEvent(
                NotificationType.TaskAssigned,
                targetId,
                Message,
                NotificationAudience.ForUsers(season.Id, household.Worker.Id, household.Owner.Id)),
            ct);

        Assert.Equal([household.Worker.Id], recipients);
        var saved = Assert.Single(await ReadAllAsync(household, ct));
        Assert.Equal(household.Worker.Id, saved.RecipientId);
        Assert.Equal(household.Household.Id, saved.HouseholdId);
        Assert.Equal(NotificationType.TaskAssigned, saved.Type);
        Assert.Equal(targetId, saved.TargetId);
        Assert.Equal(Message, saved.Message);
        Assert.Equal(household.Owner.Id, saved.ActorId);
        Assert.Null(saved.ReadAt);
        Assert.Null(saved.DedupKey);
    }

    [Fact(DisplayName = "BR-NTF-03: Nhận, từ chối, hoàn thành báo người giao và Chủ hộ; Chủ hộ là người giao chỉ nhận một thông báo")]
    public async Task Notify_AssignerAndOwner_OneNotificationPerPerson()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);

        // Thành viên giao, Nhân công nhận việc: người giao và Chủ hộ.
        var byMember = await NotifyAsync(
            household.Worker,
            new NotificationEvent(
                NotificationType.TaskAccepted,
                Guid.CreateVersion7(),
                "Nhân công A đã nhận việc Tưới nước.",
                NotificationAudience.ForUsersAndOwner(season.Id, household.Member.Id)),
            ct,
            season.Id);
        Assert.Equal(
            new[] { household.Owner.Id, household.Member.Id }.Order(),
            byMember.Order());

        // Chủ hộ vừa là người giao vừa là Chủ hộ: một thông báo.
        var byOwner = await NotifyAsync(
            household.Worker,
            new NotificationEvent(
                NotificationType.TaskCompleted,
                Guid.CreateVersion7(),
                "Nhân công A đã hoàn thành việc Tưới nước.",
                NotificationAudience.ForUsersAndOwner(season.Id, household.Owner.Id)),
            ct,
            season.Id);
        Assert.Equal([household.Owner.Id], byOwner);

        var saved = await ReadAllAsync(household, ct);
        Assert.Equal(3, saved.Count);
        Assert.Single(saved, n => n.Type == NotificationType.TaskCompleted);
    }

    [Fact(DisplayName = "BR-NTF-02: Người nhận xét theo quyền lúc tạo: người giao đã bị thu hồi phân công mùa vụ thì không nhận")]
    public async Task Notify_NamedUserOutOfSeason_Skipped()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);

        // Thành viên không còn phân công mùa vụ, nên không còn xem được công việc.
        var recipients = await NotifyAsync(
            household.Worker,
            new NotificationEvent(
                NotificationType.TaskRejected,
                Guid.CreateVersion7(),
                "Nhân công A đã từ chối việc Làm cỏ.",
                NotificationAudience.ForUsersAndOwner(season.Id, household.Member.Id)),
            ct,
            season.Id);

        Assert.Equal([household.Owner.Id], recipients);
    }

    [Fact(DisplayName = "BR-NTF-03: Vật tư dưới ngưỡng báo Chủ hộ và Thành viên có quyền Quản lý kho, không báo người khác")]
    public async Task Notify_StockManagers_OwnerAndManageStockMembers()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, _) = await CreateSeasonAsync(ct);

        var recipients = await NotifyAsync(
            household.Member,
            new NotificationEvent(
                NotificationType.LowStock,
                Guid.CreateVersion7(),
                "Vật tư NPK 16-16-8 đã xuống dưới ngưỡng tối thiểu.",
                NotificationAudience.ForStockManagers(),
                $"LowStock:{Guid.CreateVersion7()}:{Guid.CreateVersion7()}"),
            ct);

        Assert.Equal(
            new[] { household.Owner.Id, household.MemberWithAllPermissions.Id }.Order(),
            recipients.Order());
    }

    [Fact(DisplayName = "BR-NTF-03: Sắp thu hoạch báo Chủ hộ và Thành viên được phân công mùa vụ, không gồm Nhân công")]
    public async Task Notify_SeasonMembers_OwnerAndAssignedMembersOnly()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);

        var recipients = await NotifyAsync(
            household.MemberWithAllPermissions,
            new NotificationEvent(
                NotificationType.HarvestUpcoming,
                season.Id,
                "Mùa vụ Lúa sắp đến ngày thu hoạch dự kiến.",
                NotificationAudience.ForSeasonMembers(season.Id)),
            ct);

        // MemberWithAllPermissions chưa được phân công mùa vụ nên dù là người thao tác cũng không thuộc nhóm.
        Assert.Equal(
            new[] { household.Owner.Id, household.Member.Id }.Order(),
            recipients.Order());
    }

    [Fact(DisplayName = "BR-NTF-03, BR-TSK-13: Hoàn thành còn thiếu vật tư báo Chủ hộ và Thành viên là người tạo; Nhân công được giao không nhận")]
    public async Task Notify_TaskSupplyRecorders_ExcludesWorker()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);

        var recipients = await NotifyAsync(
            household.Worker,
            new NotificationEvent(
                NotificationType.TaskUnrecordedSupply,
                Guid.CreateVersion7(),
                "Việc Bón phân đã hoàn thành, còn vật tư chưa ghi.",
                NotificationAudience.ForTaskSupplyRecorders(season.Id, household.Member.Id, household.Worker.Id)),
            ct,
            season.Id);

        Assert.Equal(
            new[] { household.Owner.Id, household.Member.Id }.Order(),
            recipients.Order());
    }

    [Fact(DisplayName = "BR-NTF-02: Không gửi cho tài khoản đang bị khóa, không gửi cho người của hộ khác")]
    public async Task Notify_LockedOrOtherHouseholdUser_Skipped()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var other = await factory.CreateHouseholdAsync(ct);
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            await db.Users.Where(u => u.Id == household.Member.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.IsLocked, true), ct);
        }

        var recipients = await NotifyAsync(
            household.Owner,
            new NotificationEvent(
                NotificationType.TaskUpdated,
                Guid.CreateVersion7(),
                "Việc Tưới nước đã được sửa.",
                NotificationAudience.ForUsers(season.Id, household.Member.Id, household.Worker.Id, other.Worker.Id)),
            ct);

        Assert.Equal([household.Worker.Id], recipients);
        await using var check = factory.Postgres.CreateDbContext(TestCurrentUser.For(other.Owner));
        Assert.False(await check.Notifications.AnyAsync(ct));
    }

    [Fact(DisplayName = "BR-NTF-04: Trùng khóa chống lặp thì không tạo lại kể cả đã đọc; đã xóa hoặc khóa mới thì tạo")]
    public async Task Notify_DedupKey_SkipsExistingForSameRecipient()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, _) = await CreateSeasonAsync(ct);
        var supplyId = Guid.CreateVersion7();
        var firstKey = $"LowStock:{supplyId}:{Guid.CreateVersion7()}";
        NotificationEvent LowStock(string key) => new(
            NotificationType.LowStock, supplyId, "Vật tư NPK đã xuống dưới ngưỡng tối thiểu.",
            NotificationAudience.ForStockManagers(), key);

        Assert.Equal(2, (await NotifyAsync(household.Worker, LowStock(firstKey), ct)).Count);

        // Gửi lại cùng khóa trong cùng một lần lưu cũng không nhân đôi.
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Worker)))
        {
            var service = new NotificationService(db, TestCurrentUser.For(household.Worker));
            Assert.Empty(await service.NotifyAsync(LowStock(firstKey), ct));
            var secondKey = $"LowStock:{supplyId}:{Guid.CreateVersion7()}";
            Assert.Equal(2, (await service.NotifyAsync(LowStock(secondKey), ct)).Count);
            Assert.Empty(await service.NotifyAsync(LowStock(secondKey), ct));
            await db.SaveChangesAsync(ct);
        }

        // Chủ hộ đọc rồi vẫn không nhận lại; Chủ hộ xóa thì lần sau nhận lại.
        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            await db.Notifications
                .Where(n => n.RecipientId == household.Owner.Id && n.DedupKey == firstKey)
                .ExecuteUpdateAsync(n => n.SetProperty(x => x.ReadAt, ReadAt), ct);
        }

        Assert.Empty(await NotifyAsync(household.Worker, LowStock(firstKey), ct));

        await using (var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner)))
        {
            await db.Notifications
                .Where(n => n.RecipientId == household.Owner.Id && n.DedupKey == firstKey)
                .ExecuteDeleteAsync(ct);
        }

        Assert.Equal([household.Owner.Id], await NotifyAsync(household.Worker, LowStock(firstKey), ct));
        Assert.Equal(4, (await ReadAllAsync(household, ct)).Count);
    }

    [Fact(DisplayName = "BR-NTF-04: hai giao dịch cùng xét một khóa chỉ lưu một tin và giữ thay đổi nghiệp vụ")]
    public async Task Notify_TwoContextsBeforeEitherSave_PreservesBusinessChange()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var currentUser = TestCurrentUser.For(household.Owner);
        await using var first = factory.Postgres.CreateDbContext(currentUser);
        await using var second = factory.Postgres.CreateDbContext(currentUser);
        var notice = NewLowStockNotice();

        // Cả hai bên đã chọn người nhận trước khi lần lưu đầu tiên bắt đầu.
        var recipients = await new NotificationService(first, currentUser).NotifyAsync(notice, ct);
        Assert.Single(recipients);
        Assert.Equal(recipients, await new NotificationService(second, currentUser).NotifyAsync(notice, ct));
        var plot = await second.Plots.SingleAsync(p => p.Id == season.PlotId, ct);
        plot.Note = "Đã kiểm tra vật tư";
        await first.SaveChangesAsync(ct);
        await second.SaveChangesAsync(ct);

        await using var check = factory.Postgres.CreateDbContext(currentUser);
        Assert.Equal(plot.Note, await check.Plots.Where(p => p.Id == plot.Id).Select(p => p.Note).SingleAsync(ct));
        var saved = await check.Notifications.SingleAsync(ct);
        Assert.Equal(recipients[0], saved.RecipientId);
        Assert.Equal(notice.DedupKey, saved.DedupKey);
    }

    [Fact(DisplayName = "BR-NTF-04: lưu song song vẫn giữ tin khác người, khác khóa và các tin không có khóa")]
    public async Task Notify_ParallelSaves_DeduplicatesOnlySameRecipientAndKey()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var firstUser = TestCurrentUser.For(household.Owner);
        var secondUser = TestCurrentUser.For(household.Worker);
        await using var first = factory.Postgres.CreateDbContext(firstUser);
        await using var second = factory.Postgres.CreateDbContext(secondUser);
        var serviceA = new NotificationService(first, firstUser);
        var serviceB = new NotificationService(second, secondUser);
        var notice = NewLowStockNotice();
        var next = notice with { DedupKey = $"LowStock:{notice.TargetId}:{Guid.CreateVersion7()}" };
        var unkeyed = new NotificationEvent(NotificationType.PermissionsChanged, null, "Quyền đã thay đổi.",
            NotificationAudience.ForUsers(null, household.Member.Id));

        Assert.Single(await serviceA.NotifyAsync(notice, ct));
        Assert.Single(await serviceA.NotifyAsync(next, ct));
        Assert.Equal(2, (await serviceB.NotifyAsync(next, ct)).Count);
        Assert.Equal(2, (await serviceB.NotifyAsync(notice, ct)).Count);
        await serviceA.NotifyAsync(unkeyed, ct);
        await serviceA.NotifyAsync(unkeyed, ct);
        await Task.WhenAll(first.SaveChangesAsync(ct), second.SaveChangesAsync(ct));

        var saved = await ReadAllAsync(household, ct);
        Assert.Equal(6, saved.Count);
        Assert.Equal(2, saved.Count(n => n.DedupKey == null));
        foreach (var key in new[] { notice.DedupKey, next.DedupKey })
        {
            Assert.Equal(2, saved.Where(n => n.DedupKey == key).Select(n => n.RecipientId).Distinct().Count());
        }
    }

    [Fact(DisplayName = "BR-NTF-02: hủy giao dịch có khóa chống lặp không để lại tin và không giữ khóa")]
    public async Task Notify_KeyedRollback_AllowsNextSave()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var user = TestCurrentUser.For(household.Owner);
        var notice = NewLowStockNotice();
        await using (var db = factory.Postgres.CreateDbContext(user))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await new NotificationService(db, user).NotifyAsync(notice, ct);
            await db.SaveChangesAsync(ct);
            Assert.Single(await db.Notifications.ToListAsync(ct));
            await transaction.RollbackAsync(ct);
        }

        Assert.Empty(await ReadAllAsync(household, ct));
        Assert.Single(await NotifyAsync(household.Owner, notice, ct));
        Assert.Single(await ReadAllAsync(household, ct));
    }

    [Fact(DisplayName = "BR-NTF-04: vi phạm khóa chính khác khóa chống lặp vẫn phải báo lỗi")]
    public async Task Notify_DuplicatePrimaryKey_DoesNotSwallowUniqueViolation()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var user = TestCurrentUser.For(household.Owner);
        var notice = NewLowStockNotice();
        await NotifyAsync(household.Owner, notice, ct);
        var saved = Assert.Single(await ReadAllAsync(household, ct));
        await using var db = factory.Postgres.CreateDbContext(user);
        saved.DedupKey = $"LowStock:{notice.TargetId}:{Guid.CreateVersion7()}";
        db.Notifications.Add(saved);

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
        var postgres = Assert.IsType<Npgsql.PostgresException>(error.InnerException);
        Assert.Equal(Npgsql.PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("pk_notifications", postgres.ConstraintName);
        Assert.Single(await ReadAllAsync(household, ct));
    }

    private static NotificationEvent NewLowStockNotice()
    {
        var supplyId = Guid.CreateVersion7();
        return new NotificationEvent(
            NotificationType.LowStock, supplyId, "Vật tư NPK đã xuống dưới ngưỡng tối thiểu.",
            NotificationAudience.ForStockManagers(), $"LowStock:{supplyId}:{Guid.CreateVersion7()}");
    }

    [Fact(DisplayName = "BR-NTF-02: Thao tác lỗi, giao dịch rollback thì không có thông báo")]
    public async Task Notify_TransactionRolledBack_NoNotification()
    {
        var ct = TestContext.Current.CancellationToken;
        var (household, season) = await CreateSeasonAsync(ct);
        var currentUser = TestCurrentUser.For(household.Owner);

        await using (var db = factory.Postgres.CreateDbContext(currentUser))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var service = new NotificationService(db, currentUser);
            await service.NotifyAsync(
                new NotificationEvent(
                    NotificationType.TaskCancelled,
                    Guid.CreateVersion7(),
                    "Việc Tưới nước đã bị hủy.",
                    NotificationAudience.ForUsers(season.Id, household.Worker.Id)),
                ct);
            await db.SaveChangesAsync(ct);
            await transaction.RollbackAsync(ct);
        }

        // Không lưu (thao tác ném lỗi trước SaveChanges) cũng không có thông báo.
        await using (var db = factory.Postgres.CreateDbContext(currentUser))
        {
            await new NotificationService(db, currentUser).NotifyAsync(
                new NotificationEvent(
                    NotificationType.TaskCancelled,
                    Guid.CreateVersion7(),
                    "Việc Tưới nước đã bị hủy.",
                    NotificationAudience.ForUsers(season.Id, household.Worker.Id)),
                ct);
        }

        Assert.Empty(await ReadAllAsync(household, ct));
    }

    [Fact(DisplayName = "BR-NTF-02: Câu thông báo trống hoặc quá 500 ký tự bị từ chối")]
    public async Task Notify_InvalidMessage_Throws()
    {
        var ct = TestContext.Current.CancellationToken;
        var household = await factory.CreateHouseholdAsync(ct);
        var currentUser = TestCurrentUser.For(household.Owner);
        await using var db = factory.Postgres.CreateDbContext(currentUser);
        var service = new NotificationService(db, currentUser);

        foreach (var message in new[] { " ", new string('a', 501) })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => service.NotifyAsync(
                new NotificationEvent(
                    NotificationType.PermissionsChanged, null, message, NotificationAudience.ForUsers(null, household.Member.Id)),
                ct));
        }
    }

    private async Task<(TestHousehold Household, Season Season)> CreateSeasonAsync(CancellationToken ct)
    {
        var household = await factory.CreateHouseholdAsync(ct);
        var plot = await TestData.CreatePlotAsync(factory.Postgres, household, "TD001", ct);
        var season = await TestData.CreateSeasonAsync(factory.Postgres, household, plot, SeasonStatus.InProgress, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Member, ct);
        await TestData.AssignMemberAsync(factory.Postgres, household, season, household.Worker, ct);
        return (household, season);
    }

    private async Task<IReadOnlyList<Guid>> NotifyAsync(
        ApplicationUser actor,
        NotificationEvent notification,
        CancellationToken ct,
        params Guid[] assignedSeasonIds)
    {
        var currentUser = TestCurrentUser.For(actor, assignedSeasonIds);
        await using var db = factory.Postgres.CreateDbContext(currentUser);
        var recipients = await new NotificationService(db, currentUser).NotifyAsync(notification, ct);
        await db.SaveChangesAsync(ct);
        return recipients;
    }

    private async Task<List<Notification>> ReadAllAsync(TestHousehold household, CancellationToken ct)
    {
        await using var db = factory.Postgres.CreateDbContext(TestCurrentUser.For(household.Owner));
        return await db.Notifications.AsNoTracking().ToListAsync(ct);
    }
}
