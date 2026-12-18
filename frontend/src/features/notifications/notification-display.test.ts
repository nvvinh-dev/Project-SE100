import { describe, expect, it } from "vitest";
import { notificationTarget, relativeTime } from "@/features/notifications/notification-display";

describe("Thông báo", () => {
  it.each(["TaskDueSoon", "TaskOverdue"] as const)("mở công việc từ thông báo %s", (type) => {
    expect(notificationTarget({ type, targetId: "abc" })).toBe("/tasks/abc");
  });

  it("mở đúng trang theo loại và không ghép đường dẫn khi thiếu đối tượng", () => {
    expect(notificationTarget({ type: "PermissionsChanged", targetId: null })).toBe("/account");
    expect(notificationTarget({ type: "SeasonAssigned", targetId: "a" })).toBe("/seasons/a");
    expect(notificationTarget({ type: "HarvestUpcoming", targetId: "b" })).toBe("/seasons/b");
    expect(notificationTarget({ type: "LowStock", targetId: "c" })).toBe("/supplies/c");
    expect(notificationTarget({ type: "TaskAccepted", targetId: "d" })).toBe("/tasks/d");
    expect(notificationTarget({ type: "TaskUpdated", targetId: null })).toBeNull();
  });

  it("hiện thời gian tương đối theo lần tải gần nhất", () => {
    const start = "2026-12-17T00:00:00Z";
    const now = Date.parse(start);
    expect(relativeTime(start, now)).toBe("Vừa xong");
    expect(relativeTime(start, now + 300_000)).toBe("5 phút trước");
    expect(relativeTime(start, now + 3_600_000)).toBe("1 giờ trước");
    expect(relativeTime(start, now + 86_400_000)).toBe("1 ngày trước");
  });
});
