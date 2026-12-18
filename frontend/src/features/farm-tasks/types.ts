import type { ResponseWarning } from "@/lib/api-client";
import type { FarmTaskAssignmentStatus, FarmTaskStatus, FarmTaskType, Unit, UserRole } from "@/lib/enums";

export interface FarmTaskAssignmentListItem {
  id: string;
  assignedById: string;
  assignedByName: string;
  assigneeId: string;
  assigneeName: string;
  status: FarmTaskAssignmentStatus;
  createdAt: string;
  acceptedAt: string | null;
  rejectedAt: string | null;
  closedAt: string | null;
  rejectReason: string | null;
  photoIds: string[];
}

export interface FarmTaskAssigneeOption {
  userId: string;
  userCode: string | null;
  fullName: string;
  role: UserRole;
}

export interface FarmTaskPlannedSupplyInput {
  supplyId: string;
  plannedQuantity: number;
}

export interface CreateFarmTaskRequest {
  seasonId: string;
  type: FarmTaskType;
  typeOther: string | null;
  scheduledDate: string;
  assigneeId: string | null;
  plannedDurationMinutes: number | null;
  note: string | null;
  supplies: FarmTaskPlannedSupplyInput[];
  recurrenceIntervalDays?: number | null;
}

export interface UpdateFarmTaskRequest {
  type: FarmTaskType;
  typeOther: string | null;
  scheduledDate: string;
  assigneeId: string | null;
  plannedDurationMinutes: number | null;
  note: string | null;
  supplies: FarmTaskPlannedSupplyInput[];
  version: number;
}

export interface CancelFarmTaskRequest {
  version: number;
  includeRecurrenceGroup?: boolean;
}

export interface CancelRecurrenceGroupResponse {
  recurrenceGroupId: string;
  cancelledCount: number;
}

export interface FarmTaskActualSupplyInput {
  supplyId: string;
  actualQuantity: number | null;
}

export interface RecordFarmTaskResultRequest {
  status: FarmTaskStatus;
  performedDate: string | null;
  actualDurationMinutes: number | null;
  abnormalNote: string | null;
  fieldNote: string | null;
  supplies: FarmTaskActualSupplyInput[] | null;
  reason: string | null;
  version: number;
}

export interface RecordFarmTaskResultOutcome {
  data: FarmTaskDetail;
  warnings: ResponseWarning[];
}

export interface FarmTaskSupplyUsageItem {
  id: string;
  supplyId: string;
  supplyName: string;
  unit: Unit;
  plannedQuantity: number | null;
  actualQuantity: number | null;
  stockTransactionId: string | null;
  stockTransactionCode: string | null;
  currentStock: number;
  minStockLevel: number;
}

export interface WorkerFarmTaskSupplyItem {
  id: string;
  supplyId: string;
  supplyName: string;
  unit: Unit;
  plannedQuantity: number | null;
}

export interface FarmTaskResponse {
  id: string;
  code: string;
  seasonId: string;
  seasonCode: string;
  plotId: string;
  plotCode: string;
  plotLocationDescription?: string | null;
  cropId: string;
  cropCode: string;
  cropName: string;
  assigneeId: string | null;
  assigneeCode: string | null;
  assigneeName: string | null;
  type: FarmTaskType;
  typeOther: string | null;
  scheduledDate: string;
  plannedDurationMinutes: number | null;
  note: string | null;
  status: FarmTaskStatus;
  isOverdue: boolean;
  performedDate: string | null;
  actualDurationMinutes: number | null;
  abnormalNote: string | null;
  fieldNote: string | null;
  completedAt: string | null;
  cancelledAt: string | null;
  recurrenceGroupId: string | null;
  createdAt: string;
  createdById: string;
  createdByCode: string | null;
  createdByName: string | null;
  updatedAt: string | null;
  version: number;
  supplyUsages: FarmTaskSupplyUsageItem[];
  currentAssignment: FarmTaskCurrentAssignment | null;
}

export interface RejectFarmTaskRequest {
  reason: string;
  version: number;
  photos: File[];
}

/** Lần giao hiện tại; người giao lần này có thể khác người tạo công việc (FR-TSK-13). */
export interface FarmTaskCurrentAssignment {
  id: string;
  status: FarmTaskAssignmentStatus;
  assignedById: string;
  assignedByName: string | null;
  acceptedAt: string | null;
}

export interface WorkerFarmTaskResponse {
  id: string;
  code: string;
  seasonId: string;
  seasonCode: string;
  plotId: string;
  plotCode: string;
  plotLocationDescription?: string | null;
  cropId: string;
  cropCode: string;
  cropName: string;
  assigneeId: string | null;
  assigneeCode: string | null;
  assigneeName: string | null;
  type: FarmTaskType;
  typeOther: string | null;
  scheduledDate: string;
  plannedDurationMinutes: number | null;
  note: string | null;
  status: FarmTaskStatus;
  isOverdue: boolean;
  performedDate: string | null;
  actualDurationMinutes: number | null;
  abnormalNote: string | null;
  fieldNote: string | null;
  completedAt: string | null;
  updatedAt: string | null;
  version: number;
  supplyUsages: WorkerFarmTaskSupplyItem[];
  currentAssignment: FarmTaskCurrentAssignment | null;
}

export type FarmTaskDetail = FarmTaskResponse | WorkerFarmTaskResponse;

export interface FarmTaskListItem {
  id: string;
  code: string;
  seasonId: string;
  seasonCode: string;
  plotId: string;
  plotCode: string;
  plotLocationDescription?: string | null;
  cropId: string;
  cropCode: string;
  cropName: string;
  type: FarmTaskType;
  typeOther: string | null;
  scheduledDate: string;
  plannedDurationMinutes: number | null;
  assigneeId: string | null;
  assigneeCode: string | null;
  assigneeName: string | null;
  status: FarmTaskStatus;
  isOverdue: boolean;
  performedDate: string | null;
  recurrenceGroupId: string | null;
  hasUnrecordedSupplyUsage: boolean;
  unrecordedSupplyNames: string[];
}

export interface FarmTaskQuery {
  page?: number;
  pageSize?: number;
  sort?: string;
  search?: string;
  seasonId?: string;
  assigneeId?: string;
  status?: FarmTaskStatus;
  isOverdue?: boolean;
  from?: string;
  to?: string;
  mine?: boolean;
  unrecordedSupply?: boolean;
}

export interface FarmTaskRemindersResponse {
  asOfDate: string;
  upcomingDays: number;
  overdueCount: number;
  todayCount: number;
  upcomingCount: number;
  overdue: FarmTaskListItem[];
  today: FarmTaskListItem[];
  upcoming: FarmTaskListItem[];
}
