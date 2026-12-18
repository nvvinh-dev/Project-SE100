import { Badge } from "@/components/ui/badge";
import {
  farmTaskAssignmentStatusLabels,
  farmTaskStatusLabels,
  paymentStatusLabels,
  qualityGradeLabels,
  recordStatusLabels,
  seasonStatusLabels,
} from "@/lib/enum-labels";
import type {
  FarmTaskAssignmentStatus,
  FarmTaskStatus,
  PaymentStatus,
  QualityGrade,
  RecordStatus,
  SeasonStatus,
} from "@/lib/enums";
import { cn } from "@/lib/utils";

type Tone = "slate" | "blue" | "green" | "amber" | "red";

// Nền nhạt, chữ đậm cùng tông; màu luôn đi kèm chữ.
const toneClasses: Record<Tone, string> = {
  slate: "bg-slate-100 text-slate-700",
  blue: "bg-blue-100 text-blue-800",
  green: "bg-green-100 text-green-800",
  amber: "bg-amber-100 text-amber-800",
  red: "bg-red-100 text-red-800",
};

const seasonStatusTones: Record<SeasonStatus, Tone> = {
  Planned: "slate",
  InProgress: "green",
  Closed: "blue",
  Cancelled: "slate",
};

const farmTaskStatusTones: Record<FarmTaskStatus, Tone> = {
  Pending: "blue",
  WaitingForSupply: "amber",
  Done: "green",
  Cancelled: "slate",
};

// Chờ nhận vàng cam, Đã từ chối đỏ theo bảng màu; Đã nhận, Đã kết thúc chưa có trong bảng nên dùng tông của trạng thái gần nhất.
const farmTaskAssignmentStatusTones: Record<FarmTaskAssignmentStatus, Tone> = {
  Pending: "amber",
  Accepted: "green",
  Rejected: "red",
  Closed: "slate",
};

const paymentStatusTones: Record<PaymentStatus, Tone> = {
  Unpaid: "red",
  PartiallyPaid: "amber",
  Paid: "green",
};

const recordStatusTones: Record<RecordStatus, Tone> = {
  Active: "green",
  Inactive: "slate",
};

// Nhãn tính từ dữ liệu, không phải giá trị enum.
const derivedBadges = {
  /** Nhãn thêm, hiện cạnh nhãn trạng thái của công việc (`IsOverdue`). */
  Overdue: { label: "Trễ hạn", tone: "red" },
  /** Tồn vật tư dưới `MinStockLevel`. */
  BelowMinStock: { label: "Sắp hết", tone: "amber" },
  /** Tồn vật tư bằng 0. */
  OutOfStock: { label: "Hết hàng", tone: "red" },
  NegativeStock: { label: "Tồn âm", tone: "red" },
  /** Tài khoản bị Chủ hộ, Quản trị khóa (`IsLocked`). */
  Locked: { label: "Đã khóa", tone: "slate" },
} as const satisfies Record<string, { label: string; tone: Tone }>;

/** Loại bản ghi giao dịch có thể `Void`. */
export type VoidableRecord = "HarvestRecord" | "ProduceStockAdjustment" | "Sale" | "Payment" | "Expense" | "StockTransaction";

// Nhãn bản ghi đã Void theo loại, khớp chữ trên nút hủy; khác "Đã hủy" của mùa vụ, công việc (Cancel)
// để không nhầm bản ghi ghi nhầm với kế hoạch đã dừng.
const voidedLabels: Record<VoidableRecord, string> = {
  HarvestRecord: "Đã hủy phiếu",
  ProduceStockAdjustment: "Đã hủy điều chỉnh",
  Sale: "Đã hủy giao dịch",
  Payment: "Đã hủy thanh toán",
  Expense: "Đã hủy khoản chi",
  StockTransaction: "Đã hủy giao dịch",
};

export type StatusBadgeProps =
  | { kind: "SeasonStatus"; value: SeasonStatus }
  | { kind: "Voided"; record: VoidableRecord }
  | { kind: "FarmTaskStatus"; value: FarmTaskStatus }
  | { kind: "FarmTaskAssignmentStatus"; value: FarmTaskAssignmentStatus }
  | { kind: "PaymentStatus"; value: PaymentStatus }
  | { kind: "RecordStatus"; value: RecordStatus }
  | { kind: "QualityGrade"; value: QualityGrade }
  | { kind: keyof typeof derivedBadges };

function resolveBadge(props: Exclude<StatusBadgeProps, { kind: "QualityGrade" }>): { label: string; tone: Tone } {
  switch (props.kind) {
    case "SeasonStatus":
      return { label: seasonStatusLabels[props.value], tone: seasonStatusTones[props.value] };
    case "FarmTaskStatus":
      return { label: farmTaskStatusLabels[props.value], tone: farmTaskStatusTones[props.value] };
    case "FarmTaskAssignmentStatus":
      return {
        label: farmTaskAssignmentStatusLabels[props.value],
        tone: farmTaskAssignmentStatusTones[props.value],
      };
    case "PaymentStatus":
      return { label: paymentStatusLabels[props.value], tone: paymentStatusTones[props.value] };
    case "RecordStatus":
      return { label: recordStatusLabels[props.value], tone: recordStatusTones[props.value] };
    case "Voided":
      return { label: voidedLabels[props.record], tone: "slate" };
    default:
      return derivedBadges[props.kind];
  }
}

/** Nhãn trạng thái. Ví dụ `<StatusBadge kind="SeasonStatus" value="InProgress" />`, `<StatusBadge kind="Overdue" />`. */
export function StatusBadge(props: StatusBadgeProps) {
  // Loại chất lượng không mang nghĩa tốt, xấu cần cảnh báo nên dùng nhãn viền, không tô màu.
  if (props.kind === "QualityGrade") {
    return <Badge variant="outline">{qualityGradeLabels[props.value]}</Badge>;
  }
  const { label, tone } = resolveBadge(props);
  return <Badge className={cn(toneClasses[tone])}>{label}</Badge>;
}
