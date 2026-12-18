import { describe, expect, it } from "vitest";
import { notificationParams, readNotificationQuery } from "@/features/notifications/notification-query";

describe("Bộ lọc thông báo", () => {
  it.each([true, false, undefined])("giữ trạng thái đọc %s khi phân trang", (isRead) => {
    const query = { type: "LowStock", page: 2, isRead } as const;
    expect(readNotificationQuery(notificationParams(query))).toEqual(query);
  });

  it("bỏ qua giá trị lạ và không giữ tham số mặc định trên đường dẫn", () => {
    const query = readNotificationQuery(new URLSearchParams("page=-1&type=abc&isRead=123"));
    expect(query.page).toBe(1);
    expect(notificationParams(query).toString()).toBe("");
  });
});
