import { describe, expect, it } from "vitest";
import {
  formatDurationMinutes,
  hoursInputToMinutes,
  minutesToHoursInput,
} from "@/features/farm-tasks/task-format";

describe("farm-tasks duration helpers", () => {
  it("đổi số giờ thập phân sang phút nguyên dương", () => {
    expect(hoursInputToMinutes("1")).toBe(60);
    expect(hoursInputToMinutes("1,5")).toBe(90);
    expect(hoursInputToMinutes("0.75")).toBe(45);
    expect(hoursInputToMinutes("0")).toBeNull();
    expect(hoursInputToMinutes("-1")).toBeNull();
    expect(hoursInputToMinutes("abc")).toBeNull();
  });

  it("đổi phút lưu trong database sang chuỗi giờ cho ô nhập", () => {
    expect(minutesToHoursInput(90)).toBe("1,5");
    expect(minutesToHoursInput(60)).toBe("1");
    expect(minutesToHoursInput(45)).toBe("0,75");
    expect(minutesToHoursInput(null)).toBe("");
    expect(minutesToHoursInput(0)).toBe("");
  });

  it("định dạng hiển thị thời lượng gọn theo phút hoặc giờ", () => {
    expect(formatDurationMinutes(45)).toBe("45 phút");
    expect(formatDurationMinutes(60)).toBe("1 giờ");
    expect(formatDurationMinutes(90)).toBe("1,5 giờ");
    expect(formatDurationMinutes(null)).toBeNull();
  });
});
