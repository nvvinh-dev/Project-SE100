import type { NotificationQuery } from "@/features/notifications/types";
import { notificationTypes } from "@/lib/enums";

export function readNotificationQuery(params: URLSearchParams): NotificationQuery {
  const page = Number(params.get("page"));
  const status = params.get("isRead");
  return {
    page: Number.isSafeInteger(page) && page > 1 ? page : 1,
    type: notificationTypes.find((type) => type === params.get("type")),
    isRead: status === "true" || status === "false" ? status === "true" : undefined,
  };
}

export function notificationParams(query: NotificationQuery) {
  const params = new URLSearchParams();
  if (query.type) params.set("type", query.type);
  if (query.isRead !== undefined) params.set("isRead", String(query.isRead));
  if (query.page > 1) params.set("page", String(query.page));
  return params;
}
