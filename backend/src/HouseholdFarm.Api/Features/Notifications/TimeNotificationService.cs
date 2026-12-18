using System.Globalization;
using HouseholdFarm.Api.Common.Auth;
using HouseholdFarm.Api.Common.Persistence;
using HouseholdFarm.Api.Data;
using HouseholdFarm.Api.Domain.Entities;
using HouseholdFarm.Api.Domain.Enums;
using HouseholdFarm.Api.Features.FarmTasks;
using Microsoft.EntityFrameworkCore;

namespace HouseholdFarm.Api.Features.Notifications;

public sealed class TimeNotificationService(
    AppDbContext db,
    ICurrentUser currentUser,
    IFarmTaskService tasks,
    IConfiguration configuration,
    RefreshTokenRevoker userLock)
{
    public async Task CreateMissingAsync(CancellationToken ct)
    {
        currentUser.EnsureAuthenticated();
        if (currentUser.Role == UserRole.SystemAdmin)
        {
            return;
        }

        // BR-TSK-12, BR-NTF-03: dùng đúng phạm vi và mốc ngày của nhắc việc, bỏ nhóm hôm nay.
        var reminders = await tasks.GetRemindersAsync(mine: currentUser.Role != UserRole.Owner, ct);
        var candidates = new List<Notification>();
        foreach (var task in reminders.Upcoming.Concat(reminders.Overdue))
        {
            var type = task.IsOverdue ? NotificationType.TaskOverdue : NotificationType.TaskDueSoon;
            var status = task.IsOverdue ? "đã trễ hạn" : "sắp đến hạn";
            candidates.Add(Create(type, task.Id, task.ScheduledDate,
                $"{TaskLabel(task.Type)} ở thửa {task.PlotCode} {status} (ngày {task.ScheduledDate:dd/MM/yyyy})."));
        }

        if (currentUser.Role is UserRole.Owner or UserRole.Member)
        {
            var today = reminders.AsOfDate;
            var days = Math.Max(0, configuration.GetValue("Notifications:HarvestUpcomingDays", 7));
            var end = today.AddDays(days);
            // BR-NTF-03: quyền kho, tài chính không mở rộng phạm vi nhận tin thu hoạch.
            var seasons = await db.Seasons.AsNoTracking().VisibleTo(currentUser)
                .Where(s => s.Status == SeasonStatus.InProgress
                    && s.ExpectedHarvestDate >= today && s.ExpectedHarvestDate <= end)
                .Select(s => new { s.Id, s.ExpectedHarvestDate, s.Plot.Code, s.Crop.Name })
                .ToListAsync(ct);
            foreach (var season in seasons)
            {
                candidates.Add(Create(NotificationType.HarvestUpcoming, season.Id, season.ExpectedHarvestDate,
                    $"Mùa vụ {season.Name} ở thửa {season.Code} dự kiến thu hoạch ngày {season.ExpectedHarvestDate:dd/MM/yyyy}."));
            }
        }

        if (candidates.Count == 0)
        {
            return;
        }

        await ExcludeExistingAsync(candidates, ct);
        if (candidates.Count == 0)
        {
            return;
        }

        // BR-NTF-04: chỉ khóa khi có tin mới, kiểm tra lại sau khi chờ tab khác lưu xong.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await userLock.LockUserAsync(currentUser.UserId, ct);
        await ExcludeExistingAsync(candidates, ct);
        db.Notifications.AddRange(candidates);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // BR-NTF-02: không đưa nội dung tự nhập của loại Khác vào thông báo.
    private static string TaskLabel(FarmTaskType type) => type switch
    {
        FarmTaskType.LandPreparation => "Làm đất",
        FarmTaskType.Sowing => "Gieo trồng",
        FarmTaskType.Watering => "Tưới nước",
        FarmTaskType.Fertilizing => "Bón phân",
        FarmTaskType.Weeding => "Làm cỏ",
        FarmTaskType.PestInspection => "Kiểm tra sâu bệnh",
        FarmTaskType.Spraying => "Phun thuốc",
        _ => "Công việc",
    };

    private Notification Create(NotificationType type, Guid targetId, DateOnly date, string message) => new()
    {
        RecipientId = currentUser.UserId,
        Type = type,
        TargetId = targetId,
        Message = message,
        DedupKey = $"{type}:{targetId}:{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
    };

    private async Task ExcludeExistingAsync(List<Notification> candidates, CancellationToken ct)
    {
        var keys = candidates.Select(n => n.DedupKey).ToArray();
        var existing = await db.Notifications
            .Where(n => n.RecipientId == currentUser.UserId && n.DedupKey != null && keys.Contains(n.DedupKey))
            .Select(n => n.DedupKey)
            .ToHashSetAsync(ct);
        candidates.RemoveAll(n => existing.Contains(n.DedupKey));
    }
}
