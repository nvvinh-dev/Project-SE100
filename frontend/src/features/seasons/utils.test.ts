import { describe, expect, it } from "vitest";
import { formatSeasonYieldProgressLabel } from "@/features/seasons/utils";

describe("formatSeasonYieldProgressLabel", () => {
  it("hiện tiến độ phần trăm mục tiêu khi mùa vụ đang canh tác", () => {
    expect(formatSeasonYieldProgressLabel("InProgress", 340, 1000, -66)).toBe("Đã thu 34% mục tiêu");
    expect(formatSeasonYieldProgressLabel("InProgress", 0, 1000, -100)).toBe("Đã thu 0% mục tiêu");
  });

  it("chỉ hiện độ lệch sản lượng khi mùa vụ đã chốt", () => {
    expect(formatSeasonYieldProgressLabel("Closed", 1125, 1000, 12.5)).toBe("Chênh lệch +12,5%");
    expect(formatSeasonYieldProgressLabel("Closed", 800, 1000, -20)).toBe("Chênh lệch -20%");
  });

  it("ẩn nhãn khi mùa vụ ở trạng thái khác hoặc mục tiêu bằng 0", () => {
    expect(formatSeasonYieldProgressLabel("Planned", 0, 1000, -100)).toBeNull();
    expect(formatSeasonYieldProgressLabel("Cancelled", 100, 1000, -90)).toBeNull();
    expect(formatSeasonYieldProgressLabel("InProgress", 100, 0, 0)).toBeNull();
  });
});
