import type { PageQuery } from "@/lib/api-client";
import type { CropGroup, FarmTaskStatus, RecordStatus, SeasonStatus, SoilType, Unit, UserRole, WaterSource } from "@/lib/enums";

// Trùng tên DTO backend (Features/Admin/AdminDtos.cs).

/** Một tài khoản thuộc hộ, ở mức thông tin tài khoản; không có tài khoản Quản trị (BR-USR-06). */
export interface AdminAccountResponse {
  id: string;
  code: string | null;
  fullName: string;
  phone: string;
  role: UserRole;
  householdId: string;
  householdCode: string;
  householdName: string;
  isLocked: boolean;
  createdAt: string;
}

/** Tham số danh sách; `search` tìm họ tên, số điện thoại, mã hộ, tên hộ; `sort`: `fullName`, `householdCode`, `createdAt`. */
export interface AdminAccountQuery extends PageQuery {
  role?: UserRole;
  isLocked?: boolean;
}

export interface ResetAccountPasswordRequest {
  newPassword: string;
}

/** Truy cập hỗ trợ một hộ (FR-ADM-04): lý do bắt buộc (BR-GEN-06). */
export interface SupportAccessRequest {
  reason: string;
}

/** Bản tóm tắt chỉ đọc của một hộ; cố ý không có số liệu tiền (BR-USR-16). */
export interface HouseholdSupportSummaryResponse {
  household: SupportHouseholdItem;
  members: SupportMemberItem[];
  plots: SupportPlotItem[];
  crops: SupportCropItem[];
  seasons: SupportSeasonItem[];
  /** Đủ mọi trạng thái công việc, trạng thái chưa có công việc có số 0. */
  farmTaskCounts: SupportFarmTaskCountItem[];
}

export interface SupportHouseholdItem {
  id: string;
  code: string;
  name: string;
  productionAddress: string;
  contactInfo: string | null;
  createdAt: string;
}

export interface SupportMemberItem {
  id: string;
  fullName: string;
  role: UserRole;
  isLocked: boolean;
}

export interface SupportPlotItem {
  id: string;
  code: string;
  areaM2: number;
  locationDescription: string | null;
  soilType: SoilType;
  waterSource: WaterSource;
  status: RecordStatus;
}

export interface SupportCropItem {
  id: string;
  code: string;
  name: string;
  group: CropGroup;
  yieldUnit: Unit;
  status: RecordStatus;
}

export interface SupportSeasonItem {
  id: string;
  code: string;
  plotCode: string;
  plotLocationDescription: string | null;
  cropName: string;
  startDate: string;
  expectedHarvestDate: string;
  status: SeasonStatus;
}

export interface SupportFarmTaskCountItem {
  status: FarmTaskStatus;
  count: number;
}
