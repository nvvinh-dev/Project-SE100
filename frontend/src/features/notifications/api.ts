import type { NotificationListItem, NotificationQuery, NotificationSummaryResponse } from "@/features/notifications/types";
import { apiClient, type ResponseEnvelope } from "@/lib/api-client";

export async function getNotifications(query: NotificationQuery, signal: AbortSignal) {
  const { data } = await apiClient.get<ResponseEnvelope<NotificationListItem[]>>("/notifications", { params: query, signal });
  const meta = data.meta ?? { page: 1, pageSize: 20, totalCount: data.data.length };
  return { items: data.data, meta };
}

export async function deleteNotification(id: string) {
  await apiClient.delete(`/notifications/${id}`);
}

export async function getNotificationSummary(signal: AbortSignal) {
  const response = await apiClient.get<ResponseEnvelope<NotificationSummaryResponse>>("/notifications/unread-count", { signal });
  return response.data.data;
}

export async function markAsRead(id: string) {
  await apiClient.post(`/notifications/${id}/mark-as-read`);
}

export async function markAllAsRead() {
  await apiClient.post("/notifications/mark-all-as-read");
}
