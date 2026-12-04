const deviationFormat = new Intl.NumberFormat("vi-VN", {
  maximumFractionDigits: 1,
  signDisplay: "exceptZero",
});

/** Định dạng độ lệch sản lượng theo chuẩn số Việt Nam, ví dụ `-60,5%`, `+12,5%`. */
export function formatYieldDeviation(value: number): string {
  return `${deviationFormat.format(value)}%`;
}

/** Phần trăm tiến độ thu hoạch so với mục tiêu (giới hạn `0..100`). */
export function computeYieldProgressPercent(harvested: number, target: number): number {
  if (target <= 0) {
    return 0;
  }
  return Math.min(100, Math.round((harvested / target) * 100));
}

/**
 * Chuỗi mô tả tiến độ/chênh lệch sản lượng theo trạng thái mùa vụ:
 * - Đang canh tác (`InProgress`): "Đã thu X% mục tiêu".
 * - Đã chốt (`Closed`): "Chênh lệch ±X%".
 * - Trạng thái khác hoặc chưa có mục tiêu: trả `null`.
 */
export function formatSeasonYieldProgressLabel(
  status: string,
  harvested: number,
  target: number,
  yieldDeviation: number,
): string | null {
  if (target <= 0) {
    return null;
  }
  if (status === "Closed") {
    return `Chênh lệch ${formatYieldDeviation(yieldDeviation)}`;
  }
  if (status === "InProgress") {
    const percent = Math.round((harvested / target) * 100);
    return `Đã thu ${percent}% mục tiêu`;
  }
  return null;
}
