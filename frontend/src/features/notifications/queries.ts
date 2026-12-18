import { useMutation, useQuery, useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useSyncExternalStore } from "react";
import { useNavigate } from "react-router";
import { useFormNavigation } from "@/app/layouts/page-context";
import { showError } from "@/components/common/toast";
import { getFarmTask } from "@/features/farm-tasks/api";
import { farmTaskKeys } from "@/features/farm-tasks/queries";
import {
  deleteNotification,
  getNotifications,
  getNotificationSummary,
  markAllAsRead,
  markAsRead,
} from "@/features/notifications/api";
import { notificationTarget } from "@/features/notifications/notification-display";
import type { NotificationListItem, NotificationQuery } from "@/features/notifications/types";
import { getSeason } from "@/features/seasons/api";
import { seasonKeys } from "@/features/seasons/queries";
import { getSupply } from "@/features/supplies/api";
import { supplyKeys } from "@/features/supplies/queries";
import { ApiError } from "@/lib/api-error";

export const notificationKeys = {
  all: ["notifications"] as const,
  list: (query: NotificationQuery) => [...notificationKeys.all, "list", query] as const,
  summary: () => [...notificationKeys.all, "summary"] as const,
};

function subscribeVisibility(onChange: () => void) {
  document.addEventListener("visibilitychange", onChange);
  return () => document.removeEventListener("visibilitychange", onChange);
}

export function useNotificationSummary() {
  const visible = useSyncExternalStore(subscribeVisibility, () => !document.hidden);
  return useQuery({
    queryKey: notificationKeys.summary(),
    queryFn: ({ signal }) => getNotificationSummary(signal),
    enabled: visible,
    staleTime: 0,
    refetchInterval: visible ? 45_000 : false,
    refetchIntervalInBackground: false,
    refetchOnWindowFocus: false,
  });
}

export function useNotifications(query: NotificationQuery) {
  return useQuery({
    queryKey: notificationKeys.list(query),
    queryFn: ({ signal }) => getNotifications(query, signal),
  });
}

function useInboxMutation<T>(mutationFn: (value: T) => Promise<void>) {
  const client = useQueryClient();
  return useMutation({
    mutationFn,
    onSettled: () => client.invalidateQueries({ queryKey: notificationKeys.all }),
    onError: showError,
  });
}

export function useMarkAllAsRead() {
  return useInboxMutation<void>(markAllAsRead);
}

export function useMarkAsRead() {
  return useInboxMutation(markAsRead);
}

export function useDeleteNotification() {
  return useInboxMutation(deleteNotification);
}

// BR-NTF-05: kiểm tra lại quyền bằng API chi tiết kể cả khi đã có dữ liệu trong bộ nhớ.
async function loadTarget(client: QueryClient, item: NotificationListItem) {
  const id = item.targetId;
  const path = notificationTarget(item);
  if (!id || !path || path === "/account") return path;
  if (item.type === "LowStock") {
    await client.fetchQuery({ queryKey: supplyKeys.detail(id), queryFn: () => getSupply(id), staleTime: 0 });
  } else if (item.type === "HarvestUpcoming" || item.type === "SeasonAssigned") {
    await client.fetchQuery({ queryKey: seasonKeys.detail(id), queryFn: () => getSeason(id), staleTime: 0 });
  } else {
    await client.fetchQuery({ queryKey: farmTaskKeys.detail(id), queryFn: () => getFarmTask(id), staleTime: 0 });
  }
  return path;
}

export function useOpenNotification(onClose?: () => void) {
  const client = useQueryClient();
  const navigate = useNavigate();
  const { leaveForm } = useFormNavigation();
  return useMutation({
    mutationFn: async (item: NotificationListItem) => {
      if (!item.readAt) {
        await markAsRead(item.id);
        void client.invalidateQueries({ queryKey: notificationKeys.all });
      }
      return loadTarget(client, item);
    },
    onSuccess: (path) => {
      onClose?.();
      if (path) leaveForm(() => void navigate(path));
      else showUnavailable();
    },
    onError: (error) => {
      if (error instanceof ApiError && (error.code === "NOT_FOUND" || error.code === "FORBIDDEN")) {
        onClose?.();
        showUnavailable();
      } else {
        showError(error);
      }
    },
  });
}

function showUnavailable() {
  showError(new ApiError({ status: 404, code: "NOT_FOUND", message: "Nội dung này không còn xem được." }));
}
