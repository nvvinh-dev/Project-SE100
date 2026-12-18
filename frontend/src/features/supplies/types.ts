import type { PageQuery } from "@/lib/api-client";
import type { RecordStatus, StockTransactionType, SupplyGroup, Unit } from "@/lib/enums";

// Trùng tên DTO backend (Features/Supplies/SupplyDtos.cs).

/**
 * Chi tiết một vật tư. Thiếu quyền Quản lý kho thì API không trả hai trường giá; người có quyền cũng không nhận
 * `referencePrice` khi vật tư chưa có giá tham khảo.
 */
export interface SupplyResponse {
  id: string;
  code: string;
  name: string;
  group: SupplyGroup;
  unit: Unit;
  minStockLevel: number;
  stockQuantity: number;
  status: RecordStatus;
  note: string | null;
  /** Đã có giao dịch kho, không đổi được đơn vị (BR-CAT-05). */
  unitLocked: boolean;
  referencePrice?: number;
  averageUnitCost?: number;
  /** Gửi kèm khi sửa để không ghi đè thay đổi của người khác (BR-GEN-11). */
  version: number;
}

export interface SupplyListItem {
  id: string;
  code: string;
  name: string;
  group: SupplyGroup;
  unit: Unit;
  minStockLevel: number;
  stockQuantity: number;
  status: RecordStatus;
  referencePrice?: number;
  averageUnitCost?: number;
}

/** Tham số danh sách; `sort`: `code` (mặc định), `name`, `stockQuantity`, `createdAt`, thêm `-` để giảm dần. */
export interface SupplyQuery extends PageQuery {
  group?: SupplyGroup;
  status?: RecordStatus;
  /** Chỉ vật tư đang sử dụng có tồn dưới ngưỡng, vật tư tồn âm xếp trước (BR-SUP-12). */
  belowMin?: boolean;
}

/** Mã để trống thì hệ thống tự sinh dạng `VT001` (BR-CAT-01). Vật tư mới luôn đang sử dụng. */
export interface CreateSupplyRequest {
  code: string | null;
  name: string;
  group: SupplyGroup;
  unit: Unit;
  minStockLevel: number;
  referencePrice: number | null;
  note: string | null;
}

/** Không có trường tồn và giá vốn: tồn đổi qua giao dịch kho, giá vốn do hệ thống cập nhật. */
export interface UpdateSupplyRequest extends CreateSupplyRequest {
  code: string;
  status: RecordStatus;
  version: number;
}

/** Giao dịch kho. `quantity` có dấu như trong database: `Out` âm, `Adjustment` âm khi giảm tồn. */
export interface StockTransactionResponse {
  id: string;
  code: string;
  supplyId: string;
  type: StockTransactionType;
  seasonId: string | null;
  seasonCode: string | null;
  transactionDate: string;
  quantity: number;
  unitCost: number;
  totalCost: number;
  reason: string | null;
  note: string | null;
  voidedAt: string | null;
  version: number;
}

/**
 * Tạo giao dịch kho. `quantity`: `In` số dương, `Adjustment` có dấu. `unitCost` bắt buộc với `In`, loại khác lấy giá vốn
 * bình quân hiện tại. `reason` bắt buộc với `Adjustment`.
 */
export interface CreateStockTransactionRequest {
  type: StockTransactionType;
  supplyId: string;
  quantity: number;
  unitCost: number | null;
  transactionDate: string;
  seasonId: string | null;
  reason: string | null;
  note: string | null;
  requestId: string;
}

/** Nhập kho nhiều dòng chung ngày nhập (FR-SUP-11, BR-SUP-13): mỗi dòng tạo một giao dịch `In`, lưu tất cả hoặc không dòng nào. */
export interface CreateStockInLinesRequest {
  type: "In";
  transactionDate: string;
  lines: StockInLineRequest[];
}

export interface StockInLineRequest {
  requestId: string;
  supplyId: string;
  quantity: number;
  unitCost: number;
  note: string | null;
}

/** Một dòng của lịch sử giao dịch kho. `quantity` có dấu như trong database. */
export interface StockTransactionListItem {
  id: string;
  code: string;
  transactionDate: string;
  supplyId: string;
  supplyCode: string;
  supplyName: string;
  unit: Unit;
  type: StockTransactionType;
  quantity: number;
  unitCost: number;
  totalCost: number;
  seasonId: string | null;
  seasonCode: string | null;
  cropName: string | null;
  plotCode: string | null;
  seasonStartDate: string | null;
  reason: string | null;
  note: string | null;
  voidedAt: string | null;
  voidReason: string | null;
  /** Giao dịch xuất sinh từ công việc, chỉ sửa được qua công việc (BR-TSK-11). */
  isFromFarmTask: boolean;
}

/** Tham số lịch sử giao dịch kho; `from`, `to` lọc theo ngày giao dịch. */
export interface StockTransactionQuery extends PageQuery {
  supplyId?: string;
  type?: StockTransactionType;
  from?: string;
  to?: string;
  seasonId?: string;
  includeVoided?: boolean;
}

/** Hủy giao dịch kho, bắt buộc lý do (BR-GEN-06). */
export interface VoidStockTransactionRequest {
  reason: string;
}
