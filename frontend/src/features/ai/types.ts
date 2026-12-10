// Trùng tên DTO backend (Features/Ai/AiDtos.cs).
import type { FarmTaskType, Unit } from "@/lib/enums";

/** Số lượt AI của hộ trong ngày hôm nay theo giờ Việt Nam. */
export interface AIQuotaResponse {
  usageDate: string;
  used: number;
  limit: number;
  remaining: number;
}

/** Một cặp câu hỏi, câu trả lời trước đó trong phiên trò chuyện; hội thoại chỉ giữ trên trang, không lưu ở máy chủ. */
export interface AssistantExchange {
  question: string;
  answer: string;
}

export interface AskAssistantRequest {
  question: string;
  history: AssistantExchange[];
}

export interface AskAssistantResponse {
  answer: string;
  /** Số lượt sau khi đã tính lượt này. */
  quota: AIQuotaResponse;
}

/** Giới hạn độ dài câu hỏi, khớp với kiểm tra của máy chủ. */
export const ASSISTANT_QUESTION_MAX_LENGTH = 500;

/** State điều hướng khi mở `/ai` kèm câu hỏi, ví dụ từ khối "Hỏi trợ lý" của trang Hôm nay. */
export interface AssistantLocationState {
  question: string;
}

export interface CreateSeasonSummaryRequest {
  seasonId: string;
}

/** Bản tóm tắt mùa vụ do AI viết (FR-AI-01). */
export interface SeasonSummaryResponse {
  id: string;
  seasonId: string;
  content: string;
  model: string;
  createdAt: string;
  /** Tạo trước lần chốt gần nhất: mùa vụ đã được mở lại rồi chốt lại, số liệu có thể đã thay đổi (BR-AI-05). */
  createdBeforeLastClose: boolean;
}

export interface CreateSeasonSummaryResponse {
  summary: SeasonSummaryResponse;
  /** Số lượt sau khi đã tính lượt này. */
  quota: AIQuotaResponse;
}

export interface CreateTaskEntryDraftRequest {
  farmTaskId: string;
  text: string;
}

/** Một dòng vật tư trong bản nháp; `supplyId` là `null` khi AI không khớp được với vật tư của hộ. */
export interface TaskEntryDraftSupply {
  supplyId: string | null;
  supplyName: string | null;
  unit: Unit | null;
  /** Tên vật tư AI đọc được trong câu. */
  readName: string;
  /** Lượng theo đơn vị của vật tư; `null` khi câu không nêu hoặc nêu khác đơn vị. */
  actualQuantity: number | null;
}

/** Bản nháp (`aiDraft`) kết quả công việc tách từ câu tự nhiên (FR-AI-03); chưa có gì được lưu. */
export interface TaskEntryDraftResponse {
  performedDate: string | null;
  actualDurationMinutes: number | null;
  abnormalNote: string | null;
  fieldNote: string | null;
  supplies: TaskEntryDraftSupply[];
  quota: AIQuotaResponse;
}

/** Giới hạn độ dài câu mô tả, khớp với kiểm tra của máy chủ. */
export const TASK_ENTRY_TEXT_MAX_LENGTH = 500;

export interface CreateTaskPlanDraftRequest {
  seasonId: string;
}

export interface TaskPlanDraftSupply {
  supplyId: string;
  supplyName: string;
  unit: Unit;
  /** Lượng theo đơn vị của vật tư; `null` khi AI không rõ, người dùng tự nhập. */
  plannedQuantity: number | null;
}

/** Một công việc AI gợi ý; ngày dự kiến nằm trong khoảng của mùa vụ. */
export interface TaskPlanDraftItem {
  type: FarmTaskType;
  typeOther: string | null;
  scheduledDate: string;
  note: string | null;
  supplies: TaskPlanDraftSupply[];
}

/** Bản nháp (`aiDraft`) lịch công việc của mùa vụ (FR-AI-04); chưa có gì được lưu. */
export interface TaskPlanDraftResponse {
  /** `false` khi hộ chưa có dữ liệu để gợi ý: AI không được gọi, không tính lượt. */
  hasSourceData: boolean;
  tasks: TaskPlanDraftItem[];
  quota: AIQuotaResponse;
}
