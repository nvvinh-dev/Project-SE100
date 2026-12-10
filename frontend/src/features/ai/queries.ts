import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  askAssistant,
  createSeasonSummary,
  createTaskEntryDraft,
  createTaskPlanDraft,
  getAIQuota,
  getSeasonSummary,
} from "@/features/ai/api";
import { ApiError } from "@/lib/api-error";

export const aiKeys = {
  all: ["ai"] as const,
  quota: () => [...aiKeys.all, "quota"] as const,
  seasonSummary: (seasonId: string) => [...aiKeys.all, "season-summary", seasonId] as const,
};

/** Số lượt AI còn lại hôm nay, dùng chung cho mọi tính năng AI. */
export function useAIQuota() {
  return useQuery({ queryKey: aiKeys.quota(), queryFn: getAIQuota });
}

export function useAskAssistant() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: askAssistant,
    // Phản hồi đã kèm số lượt sau lượt này, không cần gọi lại API số lượt.
    onSuccess: (response) => queryClient.setQueryData(aiKeys.quota(), response.quota),
    onError: (error) => {
      // Hết lượt thì số lượt trên trang đã cũ; tải lại để dòng "Còn x/y lượt" khớp với máy chủ.
      if (error instanceof ApiError && error.code === "AI_QUOTA_EXCEEDED") {
        void queryClient.invalidateQueries({ queryKey: aiKeys.quota() });
      }
    },
  });
}

/** Bản tóm tắt mới nhất của mùa vụ đã chốt (FR-AI-01). */
export function useSeasonSummary(seasonId: string, enabled = true) {
  return useQuery({
    queryKey: aiKeys.seasonSummary(seasonId),
    queryFn: () => getSeasonSummary(seasonId),
    enabled,
  });
}

export function useCreateSeasonSummary(seasonId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => createSeasonSummary({ seasonId }),
    onSuccess: (response) => {
      queryClient.setQueryData(aiKeys.seasonSummary(seasonId), response.summary);
      queryClient.setQueryData(aiKeys.quota(), response.quota);
    },
    onError: (error) => {
      if (error instanceof ApiError && error.code === "AI_QUOTA_EXCEEDED") {
        void queryClient.invalidateQueries({ queryKey: aiKeys.quota() });
      }
    },
  });
}

export function useCreateTaskEntryDraft() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: createTaskEntryDraft,
    onSuccess: (response) => queryClient.setQueryData(aiKeys.quota(), response.quota),
    onError: (error) => {
      if (error instanceof ApiError && error.code === "AI_QUOTA_EXCEEDED") {
        void queryClient.invalidateQueries({ queryKey: aiKeys.quota() });
      }
    },
  });
}

export function useCreateTaskPlanDraft() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: createTaskPlanDraft,
    onSuccess: (response) => queryClient.setQueryData(aiKeys.quota(), response.quota),
    onError: (error) => {
      if (error instanceof ApiError && error.code === "AI_QUOTA_EXCEEDED") {
        void queryClient.invalidateQueries({ queryKey: aiKeys.quota() });
      }
    },
  });
}
