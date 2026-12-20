using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Errors;
using HouseholdFarm.Api.Common.Persistence;
using HouseholdFarm.Api.Common.Responses;
using HouseholdFarm.Api.Common.Storage;
using HouseholdFarm.Api.Common.Time;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.Notifications;
using HouseholdFarm.Api.Features.Seasons;
using HouseholdFarm.Api.Features.Supplies;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.FarmTasks;

public sealed class FarmTaskService(
    AppDbContext db,
    ICurrentUser currentUser,
    IAppClock clock,
    IConfiguration configuration,
    ISeasonStateGuard seasonStateGuard,
    IStockService stockService,
    IFarmTaskAssignmentService assignmentService,
    INotificationService notifications,
    ImageFileReader imageReader,
    IFileStorage storage,
    ILogger<FarmTaskService> logger) : IFarmTaskService
{
    private async Task NotifyAssigneesAsync(IEnumerable<FarmTask> tasks, NotificationType type, CancellationToken ct)
    {
        // BR-NTF-03: mỗi việc trong nhóm lặp có người nhận và đích mở riêng.
        foreach (var group in tasks.Where(t => t.AssigneeId.HasValue).GroupBy(t => t.SeasonId))
        {
            var items = group.Select(t => new AssigneeNotification(t.Id, t.AssigneeId!.Value, type switch
            {
                NotificationType.TaskAssigned => $"Bạn được giao công việc ngày {t.ScheduledDate:dd/MM/yyyy}.",
                NotificationType.TaskUpdated => $"Công việc ngày {t.ScheduledDate:dd/MM/yyyy} đã được cập nhật.",
                NotificationType.TaskCancelled => $"Công việc ngày {t.ScheduledDate:dd/MM/yyyy} đã bị hủy.",
                _ => throw new ArgumentOutOfRangeException(nameof(type)),
            })).ToList();
            await notifications.NotifyAssigneesAsync(group.Key, type, items, ct);
        }
    }

    public async Task<PagedResult<FarmTaskListItem>> GetListAsync(FarmTaskQuery query, CancellationToken ct)
    {
        currentUser.EnsureHouseholdUser();

        var today = clock.Today;
        var tasks = db.FarmTasks
            .AsNoTracking()
            .VisibleTo(currentUser);

        if (query.SeasonId.HasValue)
        {
            tasks = tasks.Where(t => t.SeasonId == query.SeasonId.Value);
        }

        if (query.Mine)
        {
            var userId = currentUser.UserId;
            tasks = tasks.Where(t => t.AssigneeId == userId);
        }
        else if (query.AssigneeId.HasValue)
        {
            tasks = tasks.Where(t => t.AssigneeId == query.AssigneeId.Value);
        }

        if (query.Status.HasValue)
        {
            tasks = tasks.Where(t => t.Status == query.Status.Value);
        }

        if (query.IsOverdue.HasValue)
        {
            if (query.IsOverdue.Value)
            {
                tasks = tasks.Where(t =>
                    (t.Status == FarmTaskStatus.Pending || t.Status == FarmTaskStatus.WaitingForSupply)
                    && t.ScheduledDate < today);
            }
            else
            {
                tasks = tasks.Where(t =>
                    (t.Status != FarmTaskStatus.Pending && t.Status != FarmTaskStatus.WaitingForSupply)
                    || t.ScheduledDate >= today);
            }
        }

        if (query.UnrecordedSupply)
        {
            // BR-TSK-07, BR-TSK-13: Nhân công không được ghi vật tư nên không có công việc nào trong danh sách này.
            if (currentUser.Role == UserRole.Worker)
            {
                return new PagedResult<FarmTaskListItem>([], query.Page, query.PageSize, 0);
            }

            // BR-TSK-13: việc Done, mùa vụ InProgress, còn vật tư dự kiến chưa gắn giao dịch xuất còn hiệu lực.
            tasks = tasks.Where(t =>
                t.Status == FarmTaskStatus.Done
                && t.Season.Status == SeasonStatus.InProgress
                && t.SupplyUsages.Any(u =>
                    u.PlannedQuantity != null
                    && (u.StockTransactionId == null || u.StockTransaction!.VoidedAt != null)));

            // Ma trận quyền dòng "Ghi, sửa vật tư đã dùng": Chủ hộ cả hộ; Thành viên hộ chỉ việc giao cho mình hoặc do mình tạo.
            if (currentUser.Role == UserRole.Member)
            {
                var userId = currentUser.UserId;
                tasks = tasks.Where(t => t.AssigneeId == userId || t.CreatedById == userId);
            }
        }

        if (query.From.HasValue)
        {
            tasks = tasks.Where(t => t.ScheduledDate >= query.From.Value);
        }

        if (query.To.HasValue)
        {
            tasks = tasks.Where(t => t.ScheduledDate <= query.To.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = SearchPatterns.Contains(query.Search);
            var prefix = query.Search.Trim().ToUpperInvariant();
            tasks = tasks.Where(t =>
                t.Code.StartsWith(prefix)
                || EF.Functions.ILike(t.Season.Plot.Code, pattern, SearchPatterns.EscapeCharacter)
                || EF.Functions.ILike(t.Season.Crop.Name, pattern, SearchPatterns.EscapeCharacter)
                || (t.TypeOther != null && EF.Functions.ILike(t.TypeOther, pattern, SearchPatterns.EscapeCharacter))
                || (t.Note != null && EF.Functions.ILike(t.Note, pattern, SearchPatterns.EscapeCharacter))
                || (t.Assignee != null && EF.Functions.ILike(t.Assignee.FullName, pattern, SearchPatterns.EscapeCharacter)));
        }

        return await ProjectListItems(
                Sort(tasks, query.Sort).ThenBy(t => t.Id),
                today,
                includeUnrecordedSupplies: currentUser.Role != UserRole.Worker)
            .ToPagedResultAsync(query, ct);
    }

    public async Task<FarmTaskRemindersResponse> GetRemindersAsync(bool mine, CancellationToken ct)
    {
        currentUser.EnsureHouseholdUser();

        // BR-TSK-12: số ngày sắp tới đọc từ cấu hình Reminders:UpcomingDays, ngày "hôm nay" tính theo giờ Việt Nam qua IAppClock.
        var upcomingDays = Math.Max(0, configuration.GetValue("Reminders:UpcomingDays", 3));
        var today = clock.Today;
        var upcomingEnd = today.AddDays(upcomingDays);

        var tasks = db.FarmTasks
            .AsNoTracking()
            .VisibleTo(currentUser)
            .Where(t => (t.Status == FarmTaskStatus.Pending || t.Status == FarmTaskStatus.WaitingForSupply)
                        && t.ScheduledDate <= upcomingEnd);

        if (mine)
        {
            var userId = currentUser.UserId;
            tasks = tasks.Where(t => t.AssigneeId == userId);
        }

        var items = await ProjectListItems(
                tasks.OrderBy(t => t.ScheduledDate).ThenBy(t => t.Id),
                today,
                includeUnrecordedSupplies: false)
            .ToListAsync(ct);

        var overdue = items.Where(t => t.ScheduledDate < today).ToList();
        var todayItems = items.Where(t => t.ScheduledDate == today).ToList();
        var upcoming = items.Where(t => t.ScheduledDate > today).ToList();

        return new FarmTaskRemindersResponse(
            today,
            upcomingDays,
            overdue.Count,
            todayItems.Count,
            upcoming.Count,
            overdue,
            todayItems,
            upcoming);
    }

    private static IQueryable<FarmTaskListItem> ProjectListItems(
        IQueryable<FarmTask> query,
        DateOnly today,
        bool includeUnrecordedSupplies) =>
        query.Select(t => new FarmTaskListItem(
            t.Id,
            t.Code,
            t.SeasonId,
            t.Season.Code,
            t.Season.PlotId,
            t.Season.Plot.Code,
            t.Season.Plot.LocationDescription,
            t.Season.CropId,
            t.Season.Crop.Code,
            t.Season.Crop.Name,
            t.Type,
            t.TypeOther,
            t.ScheduledDate,
            t.PlannedDurationMinutes,
            t.AssigneeId,
            t.Assignee == null ? null : t.Assignee.Code,
            t.Assignee != null ? t.Assignee.FullName : null,
            t.Status,
            (t.Status == FarmTaskStatus.Pending || t.Status == FarmTaskStatus.WaitingForSupply)
            && t.ScheduledDate < today,
            t.PerformedDate,
            t.RecurrenceGroupId,
            includeUnrecordedSupplies
            && t.Status == FarmTaskStatus.Done
            && t.Season.Status == SeasonStatus.InProgress
            && t.SupplyUsages.Any(u =>
                u.PlannedQuantity != null
                && (u.StockTransactionId == null || u.StockTransaction!.VoidedAt != null)),
            includeUnrecordedSupplies
            && t.Status == FarmTaskStatus.Done
            && t.Season.Status == SeasonStatus.InProgress
                ? t.SupplyUsages
                    .Where(u =>
                        u.PlannedQuantity != null
                        && (u.StockTransactionId == null || u.StockTransaction!.VoidedAt != null))
                    .OrderBy(u => u.Supply.Name)
                    .Select(u => u.Supply.Name)
                    .ToList()
                : new List<string>()));

    public async Task<IReadOnlyList<FarmTaskAssigneeOption>> GetAssigneesAsync(Guid? seasonId, CancellationToken ct)
    {
        currentUser.EnsureNotWorker();

        if (seasonId.HasValue)
        {
            var seasonExists = await db.Seasons
                .AsNoTracking()
                .VisibleTo(currentUser)
                .AnyAsync(s => s.Id == seasonId.Value, ct);
            if (!seasonExists)
            {
                throw AppException.NotFound("mùa vụ");
            }

            // BR-TSK-02: Chủ hộ không có bản ghi SeasonAssignment (BR-USR-10) nên lấy trực tiếp cùng người được phân công vào mùa vụ.
            var assignedIds = db.SeasonAssignments
                .AsNoTracking()
                .Where(a => a.SeasonId == seasonId.Value)
                .Select(a => a.UserId);

            return await db.Users
                .AsNoTracking()
                .InCurrentHousehold(currentUser)
                .Where(u => !u.IsLocked && (u.Role == UserRole.Owner || assignedIds.Contains(u.Id)))
                .OrderBy(u => u.Role)
                .ThenBy(u => u.FullName)
                .Select(u => new FarmTaskAssigneeOption(u.Id, u.Code, u.FullName, u.Role))
                .ToListAsync(ct);
        }

        if (currentUser.Role == UserRole.Owner)
        {
            return await db.Users
                .AsNoTracking()
                .InCurrentHousehold(currentUser)
                .Where(u => !u.IsLocked)
                .OrderBy(u => u.Role)
                .ThenBy(u => u.FullName)
                .Select(u => new FarmTaskAssigneeOption(u.Id, u.Code, u.FullName, u.Role))
                .ToListAsync(ct);
        }

        // Thành viên hộ chỉ thấy Chủ hộ và người thuộc các mùa vụ trong phạm vi phân công của mình.
        var visibleSeasonIds = db.Seasons
            .AsNoTracking()
            .VisibleTo(currentUser)
            .Select(s => s.Id);

        var visibleAssignedIds = db.SeasonAssignments
            .AsNoTracking()
            .Where(a => visibleSeasonIds.Contains(a.SeasonId))
            .Select(a => a.UserId);

        return await db.Users
            .AsNoTracking()
            .InCurrentHousehold(currentUser)
            .Where(u => !u.IsLocked && (u.Role == UserRole.Owner || visibleAssignedIds.Contains(u.Id)))
            .OrderBy(u => u.Role)
            .ThenBy(u => u.FullName)
            .Select(u => new FarmTaskAssigneeOption(u.Id, u.Code, u.FullName, u.Role))
            .ToListAsync(ct);
    }

    public async Task<object> GetAsync(Guid id, CancellationToken ct)
    {
        currentUser.EnsureHouseholdUser();

        var task = await LoadTaskQuery()
            .AsNoTracking()
            .VisibleTo(currentUser)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("công việc");

        return await BuildDetailResultForCurrentUserAsync(task, ct);
    }

    public async Task<FarmTaskResponse> CreateAsync(CreateFarmTaskRequest request, CancellationToken ct)
    {
        currentUser.EnsureNotWorker();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // BR-GEN-12: khóa dòng mùa vụ trước khi tạo công việc để tránh chạy song song với Chốt mùa vụ.
        await seasonStateGuard.EnsureOperationAllowedAsync(request.SeasonId, SeasonOperation.ManageFarmTasks, forUpdate: true, ct);
        var assigneeRole = await EnsureAssigneeValidAsync(request.SeasonId, request.AssigneeId, ct);

        var supplyInputs = NormalizeSupplyInputs(request.Supplies);
        await EnsurePlannedSuppliesValidAsync(supplyInputs.Select(s => s.SupplyId), existingSupplyIds: [], ct);

        var taskType = request.Type!.Value;
        var task = new FarmTask
        {
            SeasonId = request.SeasonId,
            AssigneeId = request.AssigneeId,
            Type = taskType,
            TypeOther = taskType == FarmTaskType.Other ? TrimToNull(request.TypeOther) : null,
            ScheduledDate = request.ScheduledDate!.Value,
            PlannedDurationMinutes = request.PlannedDurationMinutes,
            Note = TrimToNull(request.Note),
            Status = FarmTaskStatus.Pending,
            SupplyUsages = supplyInputs
                .Select(s => new FarmTaskSupplyUsage
                {
                    SupplyId = s.SupplyId,
                    PlannedQuantity = s.PlannedQuantity,
                })
                .ToList(),
        };

        // BR-TSK-14: tạo công việc có người thực hiện thì mở lần giao đầu tiên trong cùng giao dịch.
        if (request.AssigneeId is { } assigneeId)
        {
            task.Assignments.Add(NewAssignment(assigneeId, assigneeRole!.Value, clock.UtcNow));
        }

        db.FarmTasks.Add(task);
        await NotifyAssigneesAsync([task], NotificationType.TaskAssigned, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var loaded = await LoadTaskQuery().AsNoTracking().FirstAsync(t => t.Id == task.Id, ct);
        return await BuildOwnerOrMemberResponseAsync(loaded, clock.Today, ct);
    }

    public async Task<IReadOnlyList<FarmTaskResponse>> CreateRecurringAsync(
        CreateFarmTaskRequest request,
        CancellationToken ct)
    {
        currentUser.EnsureNotWorker();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var season = await seasonStateGuard.EnsureOperationAllowedAsync(
            request.SeasonId,
            SeasonOperation.ManageFarmTasks,
            forUpdate: true,
            ct);

        var firstDate = request.ScheduledDate!.Value;
        var intervalDays = request.RecurrenceIntervalDays!.Value;

        // BR-TSK-03: ngày đầu tiên phải nhỏ hơn hoặc bằng ngày dự kiến thu hoạch của mùa vụ.
        if (firstDate > season.ExpectedHarvestDate)
        {
            throw new AppException(
                ErrorCodes.ValidationError,
                "Ngày bắt đầu lặp không được sau ngày dự kiến thu hoạch của mùa vụ.");
        }

        var assigneeRole = await EnsureAssigneeValidAsync(request.SeasonId, request.AssigneeId, ct);

        var supplyInputs = NormalizeSupplyInputs(request.Supplies);
        await EnsurePlannedSuppliesValidAsync(supplyInputs.Select(s => s.SupplyId), existingSupplyIds: [], ct);

        var groupId = Guid.CreateVersion7();
        var now = clock.UtcNow;
        var taskType = request.Type!.Value;
        var typeOther = taskType == FarmTaskType.Other ? TrimToNull(request.TypeOther) : null;
        var note = TrimToNull(request.Note);

        var createdTasks = new List<FarmTask>();
        for (var date = firstDate; date <= season.ExpectedHarvestDate; date = date.AddDays(intervalDays))
        {
            var task = new FarmTask
            {
                SeasonId = request.SeasonId,
                AssigneeId = request.AssigneeId,
                Type = taskType,
                TypeOther = typeOther,
                ScheduledDate = date,
                PlannedDurationMinutes = request.PlannedDurationMinutes,
                Note = note,
                Status = FarmTaskStatus.Pending,
                RecurrenceGroupId = groupId,
                SupplyUsages = supplyInputs
                    .Select(s => new FarmTaskSupplyUsage
                    {
                        SupplyId = s.SupplyId,
                        PlannedQuantity = s.PlannedQuantity,
                    })
                    .ToList(),
            };

            // BR-TSK-14: mỗi công việc sinh ra có lần giao riêng, nhận hay từ chối độc lập với các lần lặp khác.
            if (request.AssigneeId is { } assigneeId)
            {
                task.Assignments.Add(NewAssignment(assigneeId, assigneeRole!.Value, now));
            }

            createdTasks.Add(task);
        }

        db.FarmTasks.AddRange(createdTasks);
        await NotifyAssigneesAsync(createdTasks, NotificationType.TaskAssigned, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var createdIds = createdTasks.Select(t => t.Id).ToList();
        var loaded = await LoadTaskQuery()
            .AsNoTracking()
            .Where(t => createdIds.Contains(t.Id))
            .OrderBy(t => t.ScheduledDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        var supplyIds = loaded
            .SelectMany(t => t.SupplyUsages)
            .Select(u => u.SupplyId)
            .Distinct()
            .ToList();
        var stockBySupply = await LoadStockLookupAsync(supplyIds, ct);
        var creator = await GetCreatorAsync(loaded[0].CreatedById, ct);
        var today = clock.Today;

        return loaded
            .Select(t => MapOwnerOrMemberResponse(t, today, creator, stockBySupply))
            .ToList();
    }

    public async Task<FarmTaskResponse> UpdateAsync(Guid id, UpdateFarmTaskRequest request, CancellationToken ct)
    {
        currentUser.EnsureNotWorker();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var seasonId = await db.FarmTasks
            .AsNoTracking()
            .VisibleTo(currentUser)
            .Where(t => t.Id == id)
            .Select(t => (Guid?)t.SeasonId)
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("công việc");

        await seasonStateGuard.EnsureOperationAllowedAsync(seasonId, SeasonOperation.ManageFarmTasks, forUpdate: true, ct);

        var task = await db.FarmTasks
            .VisibleTo(currentUser)
            .Include(t => t.SupplyUsages)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("công việc");

        EnsureCanManageTaskByCreator(task, "sửa");

        // BR-TSK-01: chỉ sửa khi công việc đang Chưa làm hoặc Chờ bổ sung vật tư.
        if (task.Status is not (FarmTaskStatus.Pending or FarmTaskStatus.WaitingForSupply))
        {
            throw new AppException(
                ErrorCodes.TaskInvalidState,
                "Chỉ sửa được công việc đang ở trạng thái Chưa làm hoặc Chờ bổ sung vật tư.");
        }

        var assigneeRole = await EnsureAssigneeValidAsync(task.SeasonId, request.AssigneeId, ct);

        var supplyInputs = NormalizeSupplyInputs(request.Supplies);
        var existingSupplyIds = task.SupplyUsages.Select(u => u.SupplyId).ToHashSet();
        await EnsurePlannedSuppliesValidAsync(supplyInputs.Select(s => s.SupplyId), existingSupplyIds, ct);

        var desiredBySupply = supplyInputs.ToDictionary(s => s.SupplyId, s => s.PlannedQuantity);

        // Chốt chặn không xóa/đổi dòng vật tư đã gắn giao dịch xuất kho còn hiệu lực để giữ liên kết cho BR-TSK-10, BR-TSK-11.
        foreach (var issuedUsage in task.SupplyUsages.Where(u => u.StockTransactionId.HasValue))
        {
            if (!desiredBySupply.TryGetValue(issuedUsage.SupplyId, out var desiredPlanned)
                || desiredPlanned != issuedUsage.PlannedQuantity)
            {
                throw new AppException(
                    ErrorCodes.TaskInvalidState,
                    "Không thể xóa hoặc sửa dòng vật tư đã gắn giao dịch xuất kho tại đây. Vui lòng cập nhật qua ghi kết quả công việc.");
            }
        }

        // BR-GEN-11: kiểm soát xung đột cập nhật đồng thời bằng xmin.
        db.Entry(task).Property(t => t.Version).OriginalValue = request.Version;

        var taskType = request.Type!.Value;
        task.Type = taskType;
        task.TypeOther = taskType == FarmTaskType.Other ? TrimToNull(request.TypeOther) : null;
        task.ScheduledDate = request.ScheduledDate!.Value;
        task.AssigneeId = request.AssigneeId;
        task.PlannedDurationMinutes = request.PlannedDurationMinutes;
        task.Note = TrimToNull(request.Note);

        var existingBySupply = task.SupplyUsages.ToDictionary(u => u.SupplyId);

        // Xóa các dòng vật tư dự kiến chưa gắn giao dịch xuất không còn nằm trong danh sách mới.
        foreach (var existing in task.SupplyUsages
                     .Where(u => !u.StockTransactionId.HasValue && !desiredBySupply.ContainsKey(u.SupplyId))
                     .ToList())
        {
            db.FarmTaskSupplyUsages.Remove(existing);
        }

        // Cập nhật lượng dự kiến hoặc thêm dòng mới.
        foreach (var input in supplyInputs)
        {
            if (existingBySupply.TryGetValue(input.SupplyId, out var existing))
            {
                if (!existing.StockTransactionId.HasValue)
                {
                    existing.PlannedQuantity = input.PlannedQuantity;
                }
            }
            else
            {
                db.FarmTaskSupplyUsages.Add(new FarmTaskSupplyUsage
                {
                    FarmTaskId = task.Id,
                    SupplyId = input.SupplyId,
                    PlannedQuantity = input.PlannedQuantity,
                });
            }
        }

        // BR-TSK-14: đổi người thực hiện thì lần giao cũ kết thúc, người mới có lần giao riêng, không kế thừa việc đã nhận của lần trước.
        // Giữ nguyên người thì giữ nguyên lần giao.
        var openAssignment = await FindOpenAssignmentAsync(task.Id, ct);
        if (openAssignment?.AssigneeId != request.AssigneeId)
        {
            var now = clock.UtcNow;
            if (openAssignment is not null)
            {
                CloseAssignment(openAssignment, now);
            }

            // Lưu lần đóng trước khi thêm lần mới để chỉ mục "một lần giao đang mở" không bị vi phạm giữa chừng.
            await SaveWithConcurrencyCheckAsync(ct);

            if (request.AssigneeId is { } assigneeId)
            {
                var assignment = NewAssignment(assigneeId, assigneeRole!.Value, now);
                assignment.FarmTaskId = task.Id;
                db.FarmTaskAssignments.Add(assignment);
                await NotifyAssigneesAsync([task], NotificationType.TaskAssigned, ct);
            }
        }
        else if (db.Entry(task).State == EntityState.Modified ||
                 db.ChangeTracker.Entries<FarmTaskSupplyUsage>().Any(e =>
                     e.Entity.FarmTaskId == task.Id && e.State != EntityState.Unchanged))
        {
            await NotifyAssigneesAsync([task], NotificationType.TaskUpdated, ct);
        }

        await SaveWithConcurrencyCheckAsync(ct);
        await tx.CommitAsync(ct);

        var loaded = await LoadTaskQuery().AsNoTracking().FirstAsync(t => t.Id == task.Id, ct);
        return await BuildOwnerOrMemberResponseAsync(loaded, clock.Today, ct);
    }

    public async Task<FarmTaskResponse> CancelAsync(Guid id, CancelFarmTaskRequest request, CancellationToken ct)
    {
        currentUser.EnsureNotWorker();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var seasonId = await db.FarmTasks
            .AsNoTracking()
            .VisibleTo(currentUser)
            .Where(t => t.Id == id)
            .Select(t => (Guid?)t.SeasonId)
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("công việc");

        await seasonStateGuard.EnsureOperationAllowedAsync(seasonId, SeasonOperation.ManageFarmTasks, forUpdate: true, ct);

        var task = await db.FarmTasks
            .VisibleTo(currentUser)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("công việc");

        EnsureCanManageTaskByCreator(task, "hủy");

        // BR-TSK-01: chỉ hủy khi công việc đang Chưa làm hoặc Chờ bổ sung vật tư.
        if (task.Status is not (FarmTaskStatus.Pending or FarmTaskStatus.WaitingForSupply))
        {
            throw new AppException(
                ErrorCodes.TaskInvalidState,
                "Chỉ hủy được công việc đang ở trạng thái Chưa làm hoặc Chờ bổ sung vật tư.");
        }

        db.Entry(task).Property(t => t.Version).OriginalValue = request.Version;

        task.Status = FarmTaskStatus.Cancelled;
        task.CancelledAt = clock.UtcNow;

        // BR-TSK-14: hủy công việc thì lần giao đang mở kết thúc.
        await assignmentService.CloseOpenAssignmentsAsync([task.Id], ct);
        await NotifyAssigneesAsync([task], NotificationType.TaskCancelled, ct);

        await SaveWithConcurrencyCheckAsync(ct);
        await tx.CommitAsync(ct);

        var loaded = await LoadTaskQuery().AsNoTracking().FirstAsync(t => t.Id == task.Id, ct);
        return await BuildOwnerOrMemberResponseAsync(loaded, clock.Today, ct);
    }

    public async Task<CancelRecurrenceGroupResponse> CancelRecurrenceGroupAsync(Guid id, CancellationToken ct)
    {
        currentUser.EnsureNotWorker();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var anchor = await db.FarmTasks
            .AsNoTracking()
            .VisibleTo(currentUser)
            .Where(t => t.Id == id)
            .Select(t => new { t.Id, t.SeasonId, t.RecurrenceGroupId, t.CreatedById })
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("công việc");

        if (currentUser.Role == UserRole.Member && anchor.CreatedById != currentUser.UserId)
        {
            throw new AppException(
                ErrorCodes.Forbidden,
                "Thành viên hộ chỉ được hủy nhóm công việc lặp do mình tạo.");
        }

        if (anchor.RecurrenceGroupId is not { } recurrenceGroupId)
        {
            throw new AppException(
                ErrorCodes.TaskInvalidState,
                "Công việc này không thuộc nhóm công việc lặp nào.");
        }

        await seasonStateGuard.EnsureOperationAllowedAsync(anchor.SeasonId, SeasonOperation.ManageFarmTasks, forUpdate: true, ct);

        var groupTasks = await db.FarmTasks
            .VisibleTo(currentUser)
            .Where(t => t.RecurrenceGroupId == recurrenceGroupId)
            .ToListAsync(ct);

        // BR-TSK-04: chỉ hủy các công việc còn Pending hoặc WaitingForSupply, giữ nguyên công việc Done và Cancelled.
        var cancellableTasks = groupTasks
            .Where(t => t.Status is FarmTaskStatus.Pending or FarmTaskStatus.WaitingForSupply)
            .ToList();

        if (cancellableTasks.Count == 0)
        {
            throw new AppException(
                ErrorCodes.TaskInvalidState,
                "Nhóm lặp này không còn công việc chưa thực hiện nào để hủy.");
        }

        var now = clock.UtcNow;
        foreach (var task in cancellableTasks)
        {
            task.Status = FarmTaskStatus.Cancelled;
            task.CancelledAt = now;
        }

        await assignmentService.CloseOpenAssignmentsAsync(cancellableTasks.Select(t => t.Id).ToList(), ct);
        await NotifyAssigneesAsync(cancellableTasks, NotificationType.TaskCancelled, ct);

        await SaveWithConcurrencyCheckAsync(ct);
        await tx.CommitAsync(ct);

        return new CancelRecurrenceGroupResponse(recurrenceGroupId, cancellableTasks.Count);
    }

    private void EnsureCanManageTaskByCreator(FarmTask task, string actionLabel)
    {
        if (currentUser.Role == UserRole.Member && task.CreatedById != currentUser.UserId)
        {
            throw new AppException(
                ErrorCodes.Forbidden,
                $"Thành viên hộ chỉ được {actionLabel} công việc do mình tạo.");
        }
    }

    public async Task<object> RecordResultAsync(Guid id, RecordFarmTaskResultRequest request, CancellationToken ct)
    {
        currentUser.EnsureHouseholdUser();

        var today = clock.Today;
        var targetStatus = request.Status!.Value;

        if (request.PerformedDate.HasValue && request.PerformedDate.Value > today)
        {
            throw AppException.Validation(new Dictionary<string, string[]>
            {
                ["performedDate"] = ["Ngày thực hiện không được ở tương lai."],
            });
        }

        // BR-TSK-07: Nhân công chỉ ghi xác nhận Done, ngày thực hiện, thời lượng và ghi chú; không ghi vật tư.
        if (currentUser.Role == UserRole.Worker &&
            (targetStatus != FarmTaskStatus.Done
             || request.Supplies is { Count: > 0 }
             || !string.IsNullOrWhiteSpace(request.Reason)))
        {
            throw new AppException(
                ErrorCodes.Forbidden,
                "Nhân công chỉ được xác nhận hoàn thành và ghi chú, không được cập nhật vật tư hoặc chuyển trạng thái chờ vật tư.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var seasonId = await db.FarmTasks
            .AsNoTracking()
            .VisibleTo(currentUser)
            .Where(t => t.Id == id)
            .Select(t => (Guid?)t.SeasonId)
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("công việc");

        // BR-GEN-12: khóa dòng mùa vụ trước khi đọc và cập nhật công việc, vật tư trong giao dịch.
        // Nhân công không thấy mùa vụ qua Seasons.VisibleTo (BR-USR-14), nên khóa và kiểm tra trực tiếp trạng thái InProgress của mùa vụ chứa việc được giao.
        if (currentUser.Role == UserRole.Worker)
        {
            await LockAndEnsureSeasonInProgressForWorkerAsync(seasonId, ct);
        }
        else
        {
            await seasonStateGuard.EnsureOperationAllowedAsync(seasonId, SeasonOperation.RecordFarmTaskResult, forUpdate: true, ct);
        }

        var task = await db.FarmTasks
            .VisibleTo(currentUser)
            .Include(t => t.SupplyUsages)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("công việc");

        if (currentUser.Role == UserRole.Member
            && task.CreatedById != currentUser.UserId
            && task.AssigneeId != currentUser.UserId)
        {
            throw new AppException(
                ErrorCodes.Forbidden,
                "Thành viên hộ chỉ được ghi kết quả cho công việc do mình tạo hoặc được giao cho mình.");
        }

        // BR-TSK-06: Đã hủy không thể ghi kết quả; Đã hoàn thành chỉ được bổ sung dữ liệu, không quay lại trạng thái khác.
        if (task.Status == FarmTaskStatus.Cancelled)
        {
            throw new AppException(ErrorCodes.TaskInvalidState, "Không thể ghi kết quả cho công việc đã hủy.");
        }

        // FR-TSK-07: Nhân công không được bổ sung dữ liệu sau khi công việc đã hoàn thành.
        if (currentUser.Role == UserRole.Worker && task.Status == FarmTaskStatus.Done)
        {
            throw new AppException(
                ErrorCodes.Forbidden,
                "Nhân công không được bổ sung dữ liệu sau khi công việc đã hoàn thành.");
        }

        if (task.Status == FarmTaskStatus.Done && targetStatus != FarmTaskStatus.Done)
        {
            throw new AppException(
                ErrorCodes.TaskInvalidState,
                "Công việc đã hoàn thành không thể chuyển sang trạng thái khác.");
        }

        // BR-TSK-16: người được giao phải nhận việc trước khi tự ghi kết quả. Chủ hộ và người tạo công việc ghi thay được.
        // Đọc lần giao trong giao dịch, sau khi đã khóa mùa vụ, nên không dựa vào trạng thái nhận việc cũ phía giao diện.
        // Bổ sung dữ liệu sau Done không xét lần giao (BR-TSK-06).
        var openAssignment = task.Status == FarmTaskStatus.Done ? null : await FindOpenAssignmentAsync(task.Id, ct);
        if (openAssignment is { Status: FarmTaskAssignmentStatus.Pending }
            && openAssignment.AssigneeId == currentUser.UserId
            && currentUser.Role != UserRole.Owner
            && task.CreatedById != currentUser.UserId)
        {
            throw new AppException(
                ErrorCodes.TaskNotAccepted,
                "Bạn cần nhận việc trước khi ghi kết quả công việc này.");
        }

        // BR-GEN-11: kiểm tra version ngay sau khi khóa mùa vụ, trước khi thao tác kho.
        if (task.Version != request.Version)
        {
            throw new AppException(
                ErrorCodes.ConcurrencyConflict,
                "Công việc này vừa được người khác cập nhật. Vui lòng tải lại trước khi lưu.");
        }

        db.Entry(task).Property(t => t.Version).OriginalValue = request.Version;

        if (currentUser.Role != UserRole.Worker && request.Supplies is not null)
        {
            await ApplyActualSuppliesAsync(task, targetStatus, request.PerformedDate, request.Supplies, request.Reason, ct);
        }

        var completing = task.Status != FarmTaskStatus.Done && targetStatus == FarmTaskStatus.Done;
        if (completing)
        {
            task.CompletedAt = clock.UtcNow;

            // BR-TSK-14: hoàn thành (kể cả ghi thay khi người được giao chưa nhận) thì lần giao đang mở kết thúc.
            if (openAssignment is not null)
            {
                CloseAssignment(openAssignment, task.CompletedAt.Value);
            }
        }

        task.Status = targetStatus;
        task.PerformedDate = request.PerformedDate ?? task.PerformedDate;
        task.ActualDurationMinutes = request.ActualDurationMinutes;
        task.AbnormalNote = TrimToNull(request.AbnormalNote);
        task.FieldNote = TrimToNull(request.FieldNote);

        await SaveWithConcurrencyCheckAsync(ct);
        if (completing)
        {
            await notifications.NotifyAsync(new NotificationEvent(
                NotificationType.TaskCompleted, task.Id, "Công việc đã hoàn thành.",
                NotificationAudience.ForUsersAndOwner(task.SeasonId, openAssignment?.AssignedById)), ct);

            // BR-TSK-13: xét sau khi lưu các lần xuất trong cùng giao dịch ghi kết quả.
            if (await db.FarmTaskSupplyUsages.AnyAsync(u => u.FarmTaskId == task.Id &&
                u.PlannedQuantity != null && (u.StockTransactionId == null || u.StockTransaction!.VoidedAt != null), ct))
            {
                await notifications.NotifyAsync(new NotificationEvent(
                    NotificationType.TaskUnrecordedSupply, task.Id, "Công việc đã hoàn thành còn vật tư dự kiến chưa ghi.",
                    NotificationAudience.ForTaskSupplyRecorders(task.SeasonId, task.CreatedById, task.AssigneeId)), ct);
            }

            await db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);

        var loaded = await LoadTaskQuery().AsNoTracking().FirstAsync(t => t.Id == task.Id, ct);
        return await BuildDetailResultForCurrentUserAsync(loaded, ct);
    }

    public async Task RejectAsync(Guid id, RejectFarmTaskRequest request, CancellationToken ct)
    {
        currentUser.EnsureHouseholdUser();
        var task = await db.FarmTasks.AsNoTracking().VisibleTo(currentUser)
            .SingleOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("công việc");
        var userId = currentUser.UserId;
        if (currentUser.Role == UserRole.Owner || task.AssigneeId != userId)
        {
            if (currentUser.Role != UserRole.Owner && await db.FarmTaskAssignments.AnyAsync(
                    a => a.FarmTaskId == id && a.AssigneeId == userId, ct))
            {
                throw AssignmentEnded();
            }

            throw new AppException(ErrorCodes.Forbidden, "Chỉ người được giao việc mới từ chối được việc này.");
        }

        var assignmentId = await db.FarmTaskAssignments.AsNoTracking()
            .Where(a => a.FarmTaskId == id && a.AssigneeId == userId
                && (a.Status == FarmTaskAssignmentStatus.Pending || a.Status == FarmTaskAssignmentStatus.Accepted))
            .Select(a => (Guid?)a.Id).SingleOrDefaultAsync(ct) ?? throw AssignmentEnded();

        // BR-GEN-16: không giữ khóa khi tải ảnh. Tệp mới tự được dọn nếu giao dịch thất bại.
        var images = await imageReader.ReadEvidenceAsync(request.Photos, ct);
        await using var files = new PendingFileChanges(storage, logger);
        var photos = new List<FarmTaskAssignmentPhoto>();
        foreach (var image in images)
        {
            var key = ObjectKeys.ForEvidence(task.HouseholdId, assignmentId, image.Format);
            await files.SaveAsync(key, image, ct);
            photos.Add(new FarmTaskAssignmentPhoto
            {
                AssignmentId = assignmentId,
                ObjectKey = key,
                ContentType = ObjectKeys.ContentTypeOf(key),
                SizeBytes = image.Content.Length,
            });
        }

        // BR-TSK-17: khóa cùng thứ tự với nhận việc, kiểm tra lại đúng lần giao sau khi tải ảnh.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var seasonStatus = await LockSeasonAsync(task.SeasonId, ct);
        await LockFarmTaskAsync(id, ct);
        var assignment = await FindOpenAssignmentAsync(id, ct);
        if (assignment is null || assignment.Id != assignmentId || assignment.AssigneeId != userId)
        {
            throw AssignmentEnded();
        }

        var current = await db.FarmTasks.VisibleTo(currentUser).SingleOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("công việc");
        if (current.AssigneeId != userId || current.Status is not (FarmTaskStatus.Pending or FarmTaskStatus.WaitingForSupply))
        {
            throw AssignmentEnded();
        }

        if (seasonStatus is not (SeasonStatus.Planned or SeasonStatus.InProgress))
        {
            throw new AppException(ErrorCodes.SeasonInvalidState,
                "Chỉ từ chối được việc thuộc mùa vụ đang lên kế hoạch hoặc đang canh tác.");
        }

        db.Entry(current).Property(t => t.Version).OriginalValue = request.Version!.Value;
        current.AssigneeId = null;
        assignment.Status = FarmTaskAssignmentStatus.Rejected;
        assignment.RejectedAt = clock.UtcNow;
        assignment.RejectReason = request.Reason!.Trim();
        db.FarmTaskAssignmentPhotos.AddRange(photos);
        await notifications.NotifyAsync(new NotificationEvent(
            NotificationType.TaskRejected, current.Id, "Người được giao đã từ chối công việc.",
            NotificationAudience.ForUsersAndOwner(current.SeasonId, assignment.AssignedById)), ct);
        await SaveWithConcurrencyCheckAsync(ct);
        await tx.CommitAsync(ct);
        await files.CompleteAsync(CancellationToken.None);
    }

    private static AppException AssignmentEnded() =>
        new(ErrorCodes.TaskInvalidState, "Lần giao việc này đã kết thúc, không từ chối được nữa.");

    public async Task<object> AcceptAsync(Guid id, CancellationToken ct)
    {
        currentUser.EnsureHouseholdUser();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // BR-TSK-15: người không còn xem được công việc (ngoài phạm vi, Nhân công đã bị giao cho người khác) nhận NOT_FOUND.
        var seasonId = await db.FarmTasks
            .AsNoTracking()
            .VisibleTo(currentUser)
            .Where(t => t.Id == id)
            .Select(t => (Guid?)t.SeasonId)
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("công việc");

        // Ma trận phân quyền: công việc giao cho Chủ hộ tự nhận (BR-TSK-14), nên Chủ hộ không có thao tác nhận thủ công.
        if (currentUser.Role == UserRole.Owner)
        {
            throw new AppException(ErrorCodes.Forbidden, "Chủ hộ không có thao tác nhận công việc.");
        }

        // BR-GEN-12: khóa mùa vụ rồi tới công việc, cùng thứ tự với sửa, giao lại, ghi kết quả,
        // nên nhận việc và giao lại cùng lúc chạy lần lượt trên dữ liệu mới nhất.
        var seasonStatus = await LockSeasonAsync(seasonId, ct);
        await LockFarmTaskAsync(id, ct);

        var task = await db.FarmTasks
            .AsNoTracking()
            .VisibleTo(currentUser)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("công việc");

        var openAssignment = await FindOpenAssignmentAsync(id, ct);
        if (openAssignment is null || openAssignment.AssigneeId != currentUser.UserId)
        {
            // Lần giao của mình đã kết thúc (bị giao lại rồi bỏ người, đã từ chối, việc xong hoặc bị hủy) và chưa ai khác được giao.
            var ownAssignmentEnded = openAssignment is null
                && (task.Status is FarmTaskStatus.Done or FarmTaskStatus.Cancelled
                    || await db.FarmTaskAssignments.AnyAsync(
                        a => a.FarmTaskId == id && a.AssigneeId == currentUser.UserId, ct));

            if (ownAssignmentEnded)
            {
                throw new AppException(
                    ErrorCodes.TaskInvalidState,
                    "Lần giao việc này đã kết thúc, không nhận được nữa.");
            }

            throw new AppException(ErrorCodes.Forbidden, "Chỉ người được giao việc mới nhận được việc này.");
        }

        if (task.Status is not (FarmTaskStatus.Pending or FarmTaskStatus.WaitingForSupply))
        {
            throw new AppException(
                ErrorCodes.TaskInvalidState,
                "Chỉ nhận được công việc đang ở trạng thái Chưa làm hoặc Chờ bổ sung vật tư.");
        }

        // Bảng thao tác theo trạng thái mùa vụ, dòng "Nhận, từ chối công việc": Planned, InProgress.
        if (seasonStatus is not (SeasonStatus.Planned or SeasonStatus.InProgress))
        {
            throw new AppException(
                ErrorCodes.SeasonInvalidState,
                "Chỉ nhận được việc thuộc mùa vụ đang lên kế hoạch hoặc đang canh tác.");
        }

        // BR-TSK-15: nhận lại lần giao đã nhận thì trả về thành công, không đổi gì.
        if (openAssignment.Status == FarmTaskAssignmentStatus.Pending)
        {
            openAssignment.Status = FarmTaskAssignmentStatus.Accepted;
            openAssignment.AcceptedAt = clock.UtcNow;
            await notifications.NotifyAsync(new NotificationEvent(
                NotificationType.TaskAccepted, task.Id, "Người được giao đã nhận việc.",
                NotificationAudience.ForUsersAndOwner(task.SeasonId, openAssignment.AssignedById)), ct);
            await SaveWithConcurrencyCheckAsync(ct);
        }

        // BR-USR-14, BR-GEN-02: dựng phản hồi trong lúc còn giữ khóa để tránh lộ dữ liệu khi công việc bị giao lại ngay sau commit.
        var loaded = await LoadTaskQuery()
            .AsNoTracking()
            .VisibleTo(currentUser)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw AppException.NotFound("công việc");
        var result = await BuildDetailResultForCurrentUserAsync(loaded, ct);

        await tx.CommitAsync(ct);

        return result;
    }

    // Khóa dòng mùa vụ và đọc trạng thái. Không qua ISeasonStateGuard vì Nhân công không xem được mùa vụ (BR-USR-14);
    // phạm vi đã được kiểm tra qua công việc chứa nó.
    private async Task<SeasonStatus> LockSeasonAsync(Guid seasonId, CancellationToken ct)
    {
        var householdId = currentUser.HouseholdId ?? throw AppException.NotFound("công việc");
        await db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM seasons WHERE id = {seasonId} AND household_id = {householdId} FOR UPDATE",
            ct);

        return await db.Seasons
            .AsNoTracking()
            .Where(s => s.Id == seasonId)
            .Select(s => (SeasonStatus?)s.Status)
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("công việc");
    }

    private async Task LockFarmTaskAsync(Guid farmTaskId, CancellationToken ct)
    {
        var householdId = currentUser.HouseholdId ?? throw AppException.NotFound("công việc");
        await db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM farm_tasks WHERE id = {farmTaskId} AND household_id = {householdId} FOR UPDATE",
            ct);
    }

    private async Task ApplyActualSuppliesAsync(
        FarmTask task,
        FarmTaskStatus targetStatus,
        DateOnly? performedDate,
        IReadOnlyList<FarmTaskActualSupplyInput> inputs,
        string? rawReason,
        CancellationToken ct)
    {
        if (targetStatus is FarmTaskStatus.WaitingForSupply or FarmTaskStatus.Pending && inputs.Any(s => s.ActualQuantity is > 0))
        {
            throw AppException.Validation(new Dictionary<string, string[]>
            {
                ["supplies"] = ["Khi công việc chưa hoàn thành thì không xuất kho vật tư."],
            });
        }

        var existingBySupply = task.SupplyUsages.ToDictionary(u => u.SupplyId);
        var desiredBySupply = inputs.ToDictionary(s => s.SupplyId!.Value, s => s.ActualQuantity);

        await EnsurePlannedSuppliesValidAsync(desiredBySupply.Keys, existingBySupply.Keys.ToHashSet(), ct);

        var reason = TrimToNull(rawReason);

        // Sắp xếp theo SupplyId tăng dần để tránh khóa chéo khi gọi IStockService cho nhiều vật tư.
        var allSupplyIds = existingBySupply.Keys
            .Union(desiredBySupply.Keys)
            .OrderBy(id => id)
            .ToList();

        // BR-GEN-12, BR-GEN-15: khóa đủ toàn bộ vật tư có phát sinh xuất hoặc hủy xuất theo thứ tự tăng dần
        // trước lần lưu đầu tiên, để không lấy thêm khóa supplies sau khi đã giữ khóa dòng đếm mã XK.
        var suppliesToLock = new List<Guid>();
        foreach (var supplyId in allSupplyIds)
        {
            existingBySupply.TryGetValue(supplyId, out var existing);
            var inDesired = desiredBySupply.TryGetValue(supplyId, out var newActual);

            if (existing is not null && existing.StockTransactionId.HasValue)
            {
                var quantityRemovedOrCleared = !inDesired || newActual is null or <= 0;
                var quantityChanged = inDesired && newActual != existing.ActualQuantity;
                if (quantityRemovedOrCleared || quantityChanged)
                {
                    suppliesToLock.Add(supplyId);
                }
            }
            else if (inDesired && targetStatus == FarmTaskStatus.Done && newActual is > 0)
            {
                suppliesToLock.Add(supplyId);
            }
        }

        if (suppliesToLock.Count > 0)
        {
            await stockService.LockSuppliesForFarmTaskAsync(task.Id, suppliesToLock, ct);
        }

        foreach (var supplyId in allSupplyIds)
        {
            existingBySupply.TryGetValue(supplyId, out var existing);
            var inDesired = desiredBySupply.TryGetValue(supplyId, out var newActual);

            if (existing is not null && existing.StockTransactionId is { } oldTxId)
            {
                var quantityRemovedOrCleared = !inDesired || newActual is null or <= 0;
                var quantityChanged = inDesired && newActual != existing.ActualQuantity;

                if (quantityRemovedOrCleared)
                {
                    if (reason is null)
                    {
                        throw AppException.Validation(new Dictionary<string, string[]>
                        {
                            ["reason"] = ["Vui lòng nhập lý do khi hủy hoặc bỏ vật tư đã xuất kho."],
                        });
                    }

                    // BR-TSK-10: bỏ lượng thực dùng -> Void giao dịch xuất cũ.
                    await stockService.VoidFarmTaskStockOutAsync(oldTxId, reason, ct);
                    existing.StockTransactionId = null;
                    existing.ActualQuantity = null;

                    if (!inDesired || existing.PlannedQuantity is null)
                    {
                        db.FarmTaskSupplyUsages.Remove(existing);
                    }
                }
                else if (quantityChanged)
                {
                    if (reason is null)
                    {
                        throw AppException.Validation(new Dictionary<string, string[]>
                        {
                            ["reason"] = ["Vui lòng nhập lý do khi sửa lượng vật tư đã xuất kho."],
                        });
                    }

                    // BR-TSK-10: Void giao dịch cũ trước khi xuất kho lại lượng mới trong cùng giao dịch database.
                    await stockService.VoidFarmTaskStockOutAsync(oldTxId, reason, ct);
                    existing.StockTransactionId = null;
                    existing.ActualQuantity = null;

                    var newTx = await stockService.StockOutForFarmTaskAsync(
                        task.Id,
                        supplyId,
                        newActual!.Value,
                        performedDate,
                        ct);
                    existing.ActualQuantity = newActual.Value;
                    existing.StockTransactionId = newTx.Id;
                }

                // BR-TSK-08: cùng ActualQuantity với dòng đã có StockTransactionId -> không tạo giao dịch mới.
                // Khi bổ sung đổi performedDate cho việc Done, giao dịch đã xuất giữ nguyên transaction_date cũ; chỉ dòng đổi lượng mới xuất lại theo ngày mới.
                continue;
            }

            if (!inDesired)
            {
                if (existing is not null)
                {
                    db.FarmTaskSupplyUsages.Remove(existing);
                }
                continue;
            }

            if (targetStatus == FarmTaskStatus.Done && newActual is > 0)
            {
                var createdTx = await stockService.StockOutForFarmTaskAsync(
                    task.Id,
                    supplyId,
                    newActual.Value,
                    performedDate,
                    ct);

                if (existing is not null)
                {
                    existing.ActualQuantity = newActual.Value;
                    existing.StockTransactionId = createdTx.Id;
                }
                else
                {
                    db.FarmTaskSupplyUsages.Add(new FarmTaskSupplyUsage
                    {
                        FarmTaskId = task.Id,
                        SupplyId = supplyId,
                        ActualQuantity = newActual.Value,
                        StockTransactionId = createdTx.Id,
                    });
                }
            }
            else if (existing is not null && existing.PlannedQuantity is null)
            {
                db.FarmTaskSupplyUsages.Remove(existing);
            }
        }
    }

    private async Task<object> BuildDetailResultForCurrentUserAsync(FarmTask task, CancellationToken ct)
    {
        var today = clock.Today;
        var isOverdue = ComputeIsOverdue(task.Status, task.ScheduledDate, today);

        if (currentUser.Role == UserRole.Worker)
        {
            // BR-USR-14: tách kiểu phản hồi riêng cho Nhân công để JSON không mang các trường tồn kho, người tạo hay chi phí.
            var workerSupplies = task.SupplyUsages
                .OrderBy(u => u.Supply.Name)
                .ThenBy(u => u.Id)
                .Select(u => new WorkerFarmTaskSupplyItem(
                    u.Id,
                    u.SupplyId,
                    u.Supply.Name,
                    u.Supply.Unit,
                    u.PlannedQuantity))
                .ToList();

            return new WorkerFarmTaskResponse(
                task.Id,
                task.Code,
                task.SeasonId,
                task.Season.Code,
                task.Season.PlotId,
                task.Season.Plot.Code,
                task.Season.Plot.LocationDescription,
                task.Season.CropId,
                task.Season.Crop.Code,
                task.Season.Crop.Name,
                task.AssigneeId,
                task.Assignee?.Code,
                task.Assignee?.FullName,
                task.Type,
                task.TypeOther,
                task.ScheduledDate,
                task.PlannedDurationMinutes,
                task.Note,
                task.Status,
                isOverdue,
                task.PerformedDate,
                task.ActualDurationMinutes,
                task.AbnormalNote,
                task.FieldNote,
                task.CompletedAt,
                task.UpdatedAt,
                task.Version,
                workerSupplies,
                MapCurrentAssignment(task));
        }

        return await BuildOwnerOrMemberResponseAsync(task, today, ct);
    }
    private IQueryable<FarmTask> LoadTaskQuery() => db.FarmTasks
        .Include(t => t.Season).ThenInclude(s => s.Plot)
        .Include(t => t.Season).ThenInclude(s => s.Crop)
        .Include(t => t.Assignee)
        .Include(t => t.SupplyUsages).ThenInclude(u => u.StockTransaction)
        .Include(t => t.SupplyUsages).ThenInclude(u => u.Supply)
        .Include(t => t.Assignments.Where(a =>
                a.Status == FarmTaskAssignmentStatus.Pending || a.Status == FarmTaskAssignmentStatus.Accepted))
            .ThenInclude(a => a.AssignedBy);

    private static FarmTaskCurrentAssignment? MapCurrentAssignment(FarmTask task)
    {
        var open = task.Assignments.FirstOrDefault(a =>
            a.Status is FarmTaskAssignmentStatus.Pending or FarmTaskAssignmentStatus.Accepted);

        return open is null
            ? null
            : new FarmTaskCurrentAssignment(open.Id, open.Status, open.AssignedById, open.AssignedBy?.FullName, open.AcceptedAt);
    }

    // Lần giao đang mở của công việc, theo dõi để sửa. Chỉ mục duy nhất có điều kiện bảo đảm tối đa một dòng (BR-TSK-14).
    private Task<FarmTaskAssignment?> FindOpenAssignmentAsync(Guid farmTaskId, CancellationToken ct) =>
        db.FarmTaskAssignments.FirstOrDefaultAsync(
            a => a.FarmTaskId == farmTaskId
                 && (a.Status == FarmTaskAssignmentStatus.Pending || a.Status == FarmTaskAssignmentStatus.Accepted),
            ct);

    // BR-TSK-14: tự giao cho mình hoặc giao cho Chủ hộ thì coi như đã nhận.
    private FarmTaskAssignment NewAssignment(Guid assigneeId, UserRole assigneeRole, DateTime now)
    {
        var autoAccepted = assigneeId == currentUser.UserId || assigneeRole == UserRole.Owner;
        return new FarmTaskAssignment
        {
            AssigneeId = assigneeId,
            AssignedById = currentUser.UserId,
            Status = autoAccepted ? FarmTaskAssignmentStatus.Accepted : FarmTaskAssignmentStatus.Pending,
            AcceptedAt = autoAccepted ? now : null,
        };
    }

    private static void CloseAssignment(FarmTaskAssignment assignment, DateTime now)
    {
        assignment.Status = FarmTaskAssignmentStatus.Closed;
        assignment.ClosedAt = now;
    }

    // Trả vai trò của người thực hiện để quyết định lần giao có cần nhận việc hay không (BR-TSK-14).
    private async Task<UserRole?> EnsureAssigneeValidAsync(Guid seasonId, Guid? assigneeId, CancellationToken ct)
    {
        if (!assigneeId.HasValue)
        {
            return null;
        }

        var user = await db.Users
            .AsNoTracking()
            .InCurrentHousehold(currentUser)
            .Where(u => u.Id == assigneeId.Value)
            .Select(u => new { u.Id, u.Role, u.IsLocked })
            .FirstOrDefaultAsync(ct);

        if (user is null || user.IsLocked)
        {
            throw new AppException(
                ErrorCodes.AssigneeNotInSeason,
                "Người thực hiện phải thuộc hộ, chưa bị khóa và được phép tham gia mùa vụ này.");
        }

        // BR-TSK-02: Chủ hộ không có bản ghi SeasonAssignment nhưng luôn hợp lệ.
        if (user.Role == UserRole.Owner)
        {
            return user.Role;
        }

        var assigned = await db.SeasonAssignments
            .AsNoTracking()
            .AnyAsync(a => a.SeasonId == seasonId && a.UserId == assigneeId.Value, ct);

        if (!assigned)
        {
            throw new AppException(
                ErrorCodes.AssigneeNotInSeason,
                "Người thực hiện chưa được phân công vào mùa vụ này.");
        }

        return user.Role;
    }

    private async Task EnsurePlannedSuppliesValidAsync(
        IEnumerable<Guid> supplyIds,
        IReadOnlyCollection<Guid> existingSupplyIds,
        CancellationToken ct)
    {
        var distinctIds = supplyIds.Distinct().ToList();
        if (distinctIds.Count == 0)
        {
            return;
        }

        var supplies = await db.Supplies
            .AsNoTracking()
            .Where(s => distinctIds.Contains(s.Id))
            .Select(s => new { s.Id, s.Name, s.Status })
            .ToListAsync(ct);

        if (supplies.Count != distinctIds.Count)
        {
            throw AppException.NotFound("vật tư");
        }

        // BR-GEN-13: vật tư mới thêm vào công việc phải ở trạng thái Active; vật tư đã gắn từ trước được giữ nguyên khi sửa.
        foreach (var supply in supplies)
        {
            if (supply.Status != RecordStatus.Active && !existingSupplyIds.Contains(supply.Id))
            {
                throw new AppException(
                    ErrorCodes.CatalogInactive,
                    $"Vật tư '{supply.Name}' đang ngừng sử dụng, không thể chọn cho công việc.");
            }
        }
    }

    private static List<(Guid SupplyId, decimal PlannedQuantity)> NormalizeSupplyInputs(
        IReadOnlyList<FarmTaskPlannedSupplyInput>? supplies)
    {
        if (supplies is null || supplies.Count == 0)
        {
            return [];
        }

        return supplies
            .Select(s => (SupplyId: s.SupplyId!.Value, PlannedQuantity: s.PlannedQuantity!.Value))
            .ToList();
    }

    private async Task<FarmTaskResponse> BuildOwnerOrMemberResponseAsync(FarmTask task, DateOnly today, CancellationToken ct)
    {
        var supplyIds = task.SupplyUsages.Select(u => u.SupplyId).Distinct().ToList();
        var stockBySupply = await LoadStockLookupAsync(supplyIds, ct);
        var creator = await GetCreatorAsync(task.CreatedById, ct);

        return MapOwnerOrMemberResponse(task, today, creator, stockBySupply);
    }

    private async Task<IReadOnlyDictionary<Guid, SupplyStockResponse>> LoadStockLookupAsync(
        IReadOnlyCollection<Guid> supplyIds,
        CancellationToken ct)
    {
        if (supplyIds.Count == 0)
        {
            return new Dictionary<Guid, SupplyStockResponse>();
        }

        var stocks = await stockService.GetStockAsync(supplyIds, ct);
        return stocks.ToDictionary(s => s.SupplyId);
    }

    private sealed record TaskCreator(string FullName, string? Code);

    private async Task<TaskCreator?> GetCreatorAsync(Guid userId, CancellationToken ct) =>
        await db.Users
            .AsNoTracking()
            .InCurrentHousehold(currentUser)
            .Where(u => u.Id == userId)
            .Select(u => new TaskCreator(u.FullName, u.Code))
            .FirstOrDefaultAsync(ct);

    private static FarmTaskResponse MapOwnerOrMemberResponse(
        FarmTask task,
        DateOnly today,
        TaskCreator? creator,
        IReadOnlyDictionary<Guid, SupplyStockResponse> stockBySupply)
    {
        var supplies = task.SupplyUsages
            .OrderBy(u => u.Supply.Name)
            .ThenBy(u => u.Id)
            .Select(u =>
            {
                stockBySupply.TryGetValue(u.SupplyId, out var stock);
                return new FarmTaskSupplyUsageItem(
                    u.Id,
                    u.SupplyId,
                    u.Supply.Name,
                    u.Supply.Unit,
                    u.PlannedQuantity,
                    u.ActualQuantity,
                    u.StockTransactionId,
                    u.StockTransaction?.Code,
                    stock?.StockQuantity ?? 0m,
                    stock?.MinStockLevel ?? 0m);
            })
            .ToList();

        return new FarmTaskResponse(
            task.Id,
            task.Code,
            task.SeasonId,
            task.Season.Code,
            task.Season.PlotId,
            task.Season.Plot.Code,
            task.Season.Plot.LocationDescription,
            task.Season.CropId,
            task.Season.Crop.Code,
            task.Season.Crop.Name,
            task.AssigneeId,
            task.Assignee?.Code,
            task.Assignee?.FullName,
            task.Type,
            task.TypeOther,
            task.ScheduledDate,
            task.PlannedDurationMinutes,
            task.Note,
            task.Status,
            ComputeIsOverdue(task.Status, task.ScheduledDate, today),
            task.PerformedDate,
            task.ActualDurationMinutes,
            task.AbnormalNote,
            task.FieldNote,
            task.CompletedAt,
            task.CancelledAt,
            task.RecurrenceGroupId,
            task.CreatedAt,
            task.CreatedById,
            creator?.Code,
            creator?.FullName,
            task.UpdatedAt,
            task.Version,
            supplies,
            MapCurrentAssignment(task));
    }

    private async Task LockAndEnsureSeasonInProgressForWorkerAsync(Guid seasonId, CancellationToken ct)
    {
        if (currentUser.HouseholdId is { } householdId)
        {
            await db.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM seasons WHERE id = {seasonId} AND household_id = {householdId} FOR UPDATE",
                ct);
        }

        var status = await db.Seasons
            .AsNoTracking()
            .Where(s => s.Id == seasonId)
            .Select(s => (SeasonStatus?)s.Status)
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("công việc");

        if (status != SeasonStatus.InProgress)
        {
            throw new AppException(
                ErrorCodes.SeasonInvalidState,
                "Chỉ ghi được kết quả cho công việc thuộc mùa vụ đang canh tác.");
        }
    }

    private static bool ComputeIsOverdue(FarmTaskStatus status, DateOnly scheduledDate, DateOnly today) =>
        (status is FarmTaskStatus.Pending or FarmTaskStatus.WaitingForSupply) && scheduledDate < today;

    private async Task SaveWithConcurrencyCheckAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new AppException(
                ErrorCodes.ConcurrencyConflict,
                "Công việc này vừa được người khác cập nhật. Vui lòng tải lại trước khi lưu.");
        }
    }

    private static IOrderedQueryable<FarmTask> Sort(IQueryable<FarmTask> query, string? sort)
    {
        var descending = sort?.StartsWith('-') == true;
        var field = sort?.TrimStart('-');

        return (field, descending) switch
        {
            ("scheduledDate", true) => query.OrderByDescending(t => t.ScheduledDate),
            ("status", false) => query.OrderBy(t => t.Status).ThenBy(t => t.ScheduledDate),
            ("status", true) => query.OrderByDescending(t => t.Status).ThenBy(t => t.ScheduledDate),
            ("createdAt", false) => query.OrderBy(t => t.CreatedAt),
            ("createdAt", true) => query.OrderByDescending(t => t.CreatedAt),
            _ => query.OrderBy(t => t.ScheduledDate),
        };
    }

    private static string? TrimToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
