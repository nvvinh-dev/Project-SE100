import type {
  AIQuotaResponse,
  AskAssistantRequest,
  AskAssistantResponse,
  CreateSeasonSummaryRequest,
  CreateSeasonSummaryResponse,
  CreateTaskEntryDraftRequest,
  CreateTaskPlanDraftRequest,
  SeasonSummaryResponse,
  TaskEntryDraftResponse,
  TaskPlanDraftResponse,
} from "@/features/ai/types";
import { apiClient, type ResponseEnvelope } from "@/lib/api-client";

export async function getAIQuota(): Promise<AIQuotaResponse> {
  const response = await apiClient.get<ResponseEnvelope<AIQuotaResponse>>("/ai/quota");
  return response.data.data;
}

export async function askAssistant(request: AskAssistantRequest): Promise<AskAssistantResponse> {
  const response = await apiClient.post<ResponseEnvelope<AskAssistantResponse>>("/ai/assistant", request);
  return response.data.data;
}

/** Bản tóm tắt mới nhất của mùa vụ; `null` khi chưa có hoặc mùa vụ chưa chốt. */
export async function getSeasonSummary(seasonId: string): Promise<SeasonSummaryResponse | null> {
  const response = await apiClient.get<ResponseEnvelope<SeasonSummaryResponse | null>>("/ai/season-summaries", {
    params: { seasonId },
  });
  return response.data.data;
}

export async function createSeasonSummary(request: CreateSeasonSummaryRequest): Promise<CreateSeasonSummaryResponse> {
  const response = await apiClient.post<ResponseEnvelope<CreateSeasonSummaryResponse>>("/ai/season-summaries", request);
  return response.data.data;
}

/** Tách câu tự nhiên thành bản nháp kết quả công việc; máy chủ không lưu gì (FR-AI-03). */
export async function createTaskEntryDraft(request: CreateTaskEntryDraftRequest): Promise<TaskEntryDraftResponse> {
  const response = await apiClient.post<ResponseEnvelope<TaskEntryDraftResponse>>("/ai/task-entry-drafts", request);
  return response.data.data;
}

/** Gợi ý lịch công việc cho mùa vụ; máy chủ không lưu gì (FR-AI-04). */
export async function createTaskPlanDraft(request: CreateTaskPlanDraftRequest): Promise<TaskPlanDraftResponse> {
  const response = await apiClient.post<ResponseEnvelope<TaskPlanDraftResponse>>("/ai/task-plan-drafts", request);
  return response.data.data;
}
