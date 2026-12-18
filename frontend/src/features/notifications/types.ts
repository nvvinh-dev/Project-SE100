import type { NotificationType } from "@/lib/enums";

export interface NotificationListItem {
  id: string;
  type: NotificationType;
  targetId: string | null;
  message: string;
  createdAt: string;
  readAt: string | null;
}

export interface NotificationSummaryResponse {
  unreadCount: number;
  recent: NotificationListItem[];
}
