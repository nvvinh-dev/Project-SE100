import { toast } from "sonner";
import type { ResponseWarning } from "@/lib/api-client";
import { getErrorMessage } from "@/lib/api-error";

// Chỉ thông báo thành công tự tắt. Cảnh báo, lỗi để người dùng tự tắt: cảnh báo thường báo điều ảnh hưởng tới số liệu
// (tồn âm, vượt mục tiêu...) nên phải kịp đọc hết câu.
const SUCCESS_DURATION_MS = 3_000;

/** Thông báo ngắn nền xanh, ví dụ "Đã lưu thửa đất.". */
export function showSuccess(message: string) {
  toast.success(message, { duration: SUCCESS_DURATION_MS });
}

/** Thông báo ngắn nền vàng cam; người dùng tự tắt. */
export function showWarning(message: string) {
  toast.warning(message, {
    duration: Number.POSITIVE_INFINITY,
    closeButton: true,
  });
}

/** Hiện từng `warnings` của phản hồi thành công, mỗi cảnh báo một thông báo. */
export function showWarnings(warnings: readonly ResponseWarning[]) {
  for (const warning of warnings) {
    showWarning(warning.message);
  }
}

/** Thông báo ngắn nền đỏ với nguyên văn câu lỗi của backend; người dùng tự tắt. */
export function showError(error: unknown) {
  toast.error(getErrorMessage(error), {
    duration: Number.POSITIVE_INFINITY,
    closeButton: true,
  });
}
