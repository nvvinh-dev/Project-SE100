import { farmTaskTypeLabels } from "@/lib/enum-labels";
import type { FarmTaskType } from "@/lib/enums";
import { parseDecimalInput } from "@/lib/format";

const hoursDisplayFormat = new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 2 });

export function formatFarmTaskTitle(task: { type: FarmTaskType; typeOther: string | null }): string {
  if (task.type === "Other" && task.typeOther) {
    return task.typeOther;
  }
  return farmTaskTypeLabels[task.type];
}

/** Đổi số phút lưu trong DB sang chuỗi giờ dùng cho ô nhập (ví dụ `90` → `"1,5"`, `60` → `"1"`). */
export function minutesToHoursInput(minutes: number | null | undefined): string {
  if (minutes === null || minutes === undefined || minutes <= 0) {
    return "";
  }
  const hours = Math.round((minutes / 60) * 100) / 100;
  return String(hours).replace(".", ",");
}

/** Đổi chuỗi giờ người dùng nhập (nhận `,` hoặc `.`, ví dụ `"1,5"`) sang số phút nguyên dương; trả `null` nếu không hợp lệ. */
export function hoursInputToMinutes(text: string): number | null {
  const parsed = parseDecimalInput(text);
  if (parsed === null || parsed <= 0) {
    return null;
  }
  const minutes = Math.round(parsed * 60);
  return minutes > 0 ? minutes : null;
}

/** Hiển thị thời lượng lưu theo phút dạng dễ đọc: `< 60` hiện phút (`45 phút`), `>= 60` hiện giờ (`1,5 giờ`). */
export function formatDurationMinutes(minutes: number | null | undefined): string | null {
  if (minutes === null || minutes === undefined || minutes <= 0) {
    return null;
  }
  if (minutes < 60) {
    return `${minutes} phút`;
  }
  return `${hoursDisplayFormat.format(minutes / 60)} giờ`;
}
