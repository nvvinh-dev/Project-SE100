import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  acceptFarmTask,
  cancelFarmTask,
  createFarmTask,
  getFarmTask,
  getFarmTaskAssignees,
  getFarmTaskAssignments,
  getFarmTaskReminders,
  getFarmTasks,
  recordFarmTaskResult,
  rejectFarmTask,
  updateFarmTask,
} from "@/features/farm-tasks/api";
import type {
  CancelFarmTaskRequest,
  CreateFarmTaskRequest,
  FarmTaskQuery,
  RecordFarmTaskResultRequest,
  RejectFarmTaskRequest,
  UpdateFarmTaskRequest,
} from "@/features/farm-tasks/types";
import { seasonKeys } from "@/features/seasons/queries";
import { stockTransactionKeys, supplyKeys } from "@/features/supplies/queries";

export const farmTaskKeys = {
  all: ["farm-tasks"] as const,
  list: (query: FarmTaskQuery) => [...farmTaskKeys.all, "list", query] as const,
  reminders: (mine: boolean) => [...farmTaskKeys.all, "reminders", mine] as const,
  detail: (id: string) => [...farmTaskKeys.all, "detail", id] as const,
  assignments: (id: string) => [...farmTaskKeys.all, "assignments", id] as const,
  assignees: (seasonId?: string) => [...farmTaskKeys.all, "assignees", seasonId ?? "all"] as const,
};

export function useFarmTaskReminders(mine = false, enabled = true) {
  return useQuery({
    queryKey: farmTaskKeys.reminders(mine),
    queryFn: () => getFarmTaskReminders(mine),
    enabled,
  });
}

export function useFarmTasks(query: FarmTaskQuery, enabled = true) {
  return useQuery({
    queryKey: farmTaskKeys.list(query),
    queryFn: () => getFarmTasks(query),
    placeholderData: keepPreviousData,
    enabled,
  });
}

export function useFarmTaskAssignees(seasonId?: string, enabled = true) {
  return useQuery({
    queryKey: farmTaskKeys.assignees(seasonId),
    queryFn: () => getFarmTaskAssignees(seasonId),
    enabled,
  });
}

export function useFarmTaskAssignments(id: string) {
  return useQuery({
    queryKey: farmTaskKeys.assignments(id),
    queryFn: ({ signal }) => getFarmTaskAssignments(id, signal),
    staleTime: 0,
    gcTime: 0,
  });
}

export function useFarmTask(id: string) {
  return useQuery({
    queryKey: farmTaskKeys.detail(id),
    queryFn: () => getFarmTask(id),
    enabled: id !== "",
  });
}

export function useCreateFarmTask() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateFarmTaskRequest) => createFarmTask(request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: farmTaskKeys.all });
      void queryClient.invalidateQueries({ queryKey: seasonKeys.all });
    },
  });
}

export function useUpdateFarmTask(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: UpdateFarmTaskRequest) => updateFarmTask(id, request),
    onSuccess: (updated) => {
      queryClient.setQueryData(farmTaskKeys.detail(id), updated);
      void queryClient.invalidateQueries({ queryKey: farmTaskKeys.all });
    },
  });
}

export function useCancelFarmTask(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CancelFarmTaskRequest) => cancelFarmTask(id, request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: farmTaskKeys.all });
      void queryClient.invalidateQueries({ queryKey: seasonKeys.all });
    },
  });
}

export function useRejectFarmTask(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: RejectFarmTaskRequest) => rejectFarmTask(id, request),
    onSuccess: () => {
      // BR-USR-14: Nhân công không còn quyền xem chi tiết sau khi từ chối.
      queryClient.removeQueries({ queryKey: farmTaskKeys.detail(id) });
      void queryClient.invalidateQueries({ queryKey: farmTaskKeys.all });
      void queryClient.invalidateQueries({ queryKey: seasonKeys.all });
    },
  });
}

export function useAcceptFarmTask(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => acceptFarmTask(id),
    onSuccess: (detail) => {
      queryClient.setQueryData(farmTaskKeys.detail(id), detail);
      // Danh sách, nhắc việc, trang Hôm nay cùng nằm dưới farmTaskKeys.all.
      void queryClient.invalidateQueries({ queryKey: farmTaskKeys.all });
    },
  });
}

export function useRecordFarmTaskResult(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: RecordFarmTaskResultRequest) => recordFarmTaskResult(id, request),
    onSuccess: (outcome) => {
      queryClient.setQueryData(farmTaskKeys.detail(id), outcome.data);
      void queryClient.invalidateQueries({ queryKey: farmTaskKeys.all });
      void queryClient.invalidateQueries({ queryKey: seasonKeys.all });
      void queryClient.invalidateQueries({ queryKey: supplyKeys.all });
      void queryClient.invalidateQueries({ queryKey: stockTransactionKeys.all });
    },
  });
}
