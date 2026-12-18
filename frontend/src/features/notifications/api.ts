import type { NotificationSummaryResponse } from "@/features/notifications/types";
import { apiClient, type ResponseEnvelope } from "@/lib/api-client";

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
