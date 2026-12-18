namespace HouseholdFarm.Api.Domain.Enums;

public enum NotificationType
{
    TaskAssigned,
    TaskUpdated,
    TaskCancelled,
    TaskAccepted,
    TaskRejected,
    TaskCompleted,
    TaskDueSoon,
    TaskOverdue,
    TaskUnrecordedSupply,
    LowStock,
    HarvestUpcoming,
    SeasonAssigned,
    PermissionsChanged,
}
