import type { NotificationListItem } from "@/features/notifications/types";

export function notificationTarget({ type, targetId }: Pick<NotificationListItem, "type" | "targetId">) {
  if (type === "PermissionsChanged") return "/account";
  if (!targetId) return null;
  if (type === "LowStock") return `/supplies/${targetId}`;
  if (type === "HarvestUpcoming" || type === "SeasonAssigned") return `/seasons/${targetId}`;
  return `/tasks/${targetId}`;
}

export function relativeTime(createdAt: string, now: number) {
  const minutes = Math.floor((now - Date.parse(createdAt)) / 60_000);
  if (minutes < 1) return "Vừa xong";
  if (minutes < 60) return `${minutes} phút trước`;
  if (minutes < 1440) return `${Math.floor(minutes / 60)} giờ trước`;
  return `${Math.floor(minutes / 1440)} ngày trước`;
}
