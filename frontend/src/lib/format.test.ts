import { describe, expect, it } from "vitest";
import {
  formatArea,
  formatDate,
  formatDateTime,
  formatMoney,
  formatPlotName,
  formatQuantity,
  formatSeasonName,
  formatWeekdayDate,
  greetingOf,
  initialOf,
  parseDecimalInput,
  shortNameOf,
  todayInVietnam,
} from "@/lib/format";

// Intl dùng khoảng trắng không ngắt dòng giữa số và đơn vị.
const NBSP = " ";

describe("formatMoney", () => {
  it.each([
    [1250000, `1.250.000${NBSP}₫`],
    [0, `0${NBSP}₫`],
    [-1250000, `-1.250.000${NBSP}₫`],
    [1250000.6, `1.250.001${NBSP}₫`],
    [-0.4, `0${NBSP}₫`],
  ])("%d → %s", (amount, expected) => {
    expect(formatMoney(amount)).toBe(expected);
  });
});

describe("formatQuantity", () => {
  it.each([
    [12.5, "Kilogram", `12,5${NBSP}kg`],
    [1500, "Kilogram", `1.500${NBSP}kg`],
    [0.125, "Liter", `0,125${NBSP}lít`],
    [2.0004, "Ton", `2${NBSP}tấn`],
    [3, "Quintal", `3${NBSP}tạ`],
  ] as const)("%d %s → %s", (value, unit, expected) => {
    expect(formatQuantity(value, unit)).toBe(expected);
  });
});

describe("formatArea", () => {
  it("mặc định hiển thị m²", () => {
    expect(formatArea(1500)).toBe(`1.500${NBSP}m²`);
    expect(formatArea(1234.5)).toBe(`1.234,5${NBSP}m²`);
  });

  it("đổi sang ha cho báo cáo năng suất", () => {
    expect(formatArea(1500, "ha")).toBe(`0,15${NBSP}ha`);
    expect(formatArea(25000, "ha")).toBe(`2,5${NBSP}ha`);
  });

  it("đổi sang sào theo hệ số của hộ, làm tròn 2 chữ số lẻ", () => {
    expect(formatArea(1500, { saoAreaM2: 360 })).toBe(`4,17${NBSP}sào`);
    expect(formatArea(1000, { saoAreaM2: 500 })).toBe(`2${NBSP}sào`);
    expect(formatArea(36000, { saoAreaM2: 360 })).toBe(`100${NBSP}sào`);
  });
});

describe("formatDate", () => {
  it("đổi yyyy-MM-dd sang dd/MM/yyyy", () => {
    expect(formatDate("2026-09-26")).toBe("26/09/2026");
    expect(formatDate("2027-01-01")).toBe("01/01/2027");
  });

  it("giữ nguyên chuỗi không đúng dạng ngày", () => {
    expect(formatDate("26/09/2026")).toBe("26/09/2026");
  });
});

describe("formatDateTime", () => {
  it.each([
    ["2026-09-26T07:30:00Z", "26/09/2026 14:30"],
    // Sau 17 giờ UTC đã sang ngày hôm sau theo giờ Việt Nam.
    ["2026-09-26T17:30:00Z", "27/09/2026 00:30"],
    ["2026-12-31T23:59:59Z", "01/01/2027 06:59"],
    ["2026-09-26T14:30:00+07:00", "26/09/2026 14:30"],
  ])("%s → %s", (instant, expected) => {
    expect(formatDateTime(instant)).toBe(expected);
  });

  it("giữ nguyên chuỗi không đọc được", () => {
    expect(formatDateTime("không phải thời điểm")).toBe("không phải thời điểm");
  });
});

describe("parseDecimalInput", () => {
  it.each([
    ["1,5", 1.5],
    ["1.5", 1.5],
    ["12", 12],
    ["0,25", 0.25],
    ["0.125", 0.125],
    [" 2,5 ", 2.5],
    ["-3,5", -3.5],
    // Dấu chấm là dấu thập phân, không phải dấu hàng nghìn.
    ["1.000", 1],
  ])("đọc %j thành %d", (text, expected) => {
    expect(parseDecimalInput(text)).toBe(expected);
  });

  it.each(["", "   ", "abc", "1,2,3", "1.000,5", "1.000.000", "1 000", ",5", "5,", "1e3", "+1"])(
    "trả null với %j",
    (text) => {
      expect(parseDecimalInput(text)).toBeNull();
    },
  );
});

describe("formatWeekdayDate", () => {
  it("ghi thứ và ngày theo giờ Việt Nam", () => {
    expect(formatWeekdayDate(new Date("2026-09-26T03:00:00Z"))).toBe("Thứ Bảy, 26/09/2026");
  });

  it("18:30 UTC đã là ngày hôm sau ở Việt Nam", () => {
    expect(formatWeekdayDate(new Date("2026-09-26T18:30:00Z"))).toBe("Chủ Nhật, 27/09/2026");
  });
});

describe("todayInVietnam", () => {
  it("trả ngày dạng yyyy-MM-dd theo giờ Việt Nam", () => {
    expect(todayInVietnam(new Date("2026-09-26T03:00:00Z"))).toBe("2026-09-26");
  });

  it("17:00 UTC đã là ngày hôm sau ở Việt Nam", () => {
    expect(todayInVietnam(new Date("2026-09-26T17:00:00Z"))).toBe("2026-09-27");
  });
});

describe("formatPlotName", () => {
  it.each([
    ["TD001", "Ruộng sau nhà", "TD001 (Ruộng sau nhà)"],
    ["TD001", "  Ruộng sau nhà  ", "TD001 (Ruộng sau nhà)"],
    ["TD001", "", "TD001"],
    ["TD001", "   ", "TD001"],
    ["TD001", null, "TD001"],
    ["TD001", undefined, "TD001"],
  ])("(%s, %s) → %s", (code, location, expected) => {
    expect(formatPlotName(code, location)).toBe(expected);
  });
});

describe("formatSeasonName", () => {
  const season = { cropName: "Lúa ST25", plotCode: "TD001", plotLocationDescription: "Ruộng sau nhà", startDate: "2026-11-01" };

  it("cây trước, thửa sau, thửa kèm vị trí", () => {
    expect(formatSeasonName(season)).toBe("Lúa ST25 · TD001 (Ruộng sau nhà)");
  });

  it("thêm ngày bắt đầu khi có withStartDate", () => {
    expect(formatSeasonName(season, { withStartDate: true })).toBe("Lúa ST25 · TD001 (Ruộng sau nhà) · 01/11/2026");
  });

  it("thửa không có vị trí thì chỉ mã", () => {
    expect(formatSeasonName({ cropName: "Lúa ST25", plotCode: "TD001" })).toBe("Lúa ST25 · TD001");
  });

  it("withStartDate mà không có ngày thì bỏ phần ngày", () => {
    expect(formatSeasonName({ cropName: "Lúa ST25", plotCode: "TD001" }, { withStartDate: true })).toBe("Lúa ST25 · TD001");
  });
});

describe("greetingOf", () => {
  it.each([
    // Giờ UTC + 7 = giờ Việt Nam.
    ["2026-12-16T22:30:00Z", "Chào buổi sáng"],
    ["2026-12-17T03:59:00Z", "Chào buổi sáng"],
    ["2026-12-17T04:00:00Z", "Chào buổi trưa"],
    ["2026-12-17T07:00:00Z", "Chào buổi chiều"],
    ["2026-12-17T11:00:00Z", "Chào buổi tối"],
    ["2026-12-17T16:59:00Z", "Chào buổi tối"],
  ])("%s → %s", (instant, expected) => {
    expect(greetingOf(new Date(instant))).toBe(expected);
  });
});

describe("shortNameOf, initialOf", () => {
  it.each([
    ["Nguyễn Văn An", "An", "A"],
    ["  Trần   thị đào ", "đào", "Đ"],
    ["Vinh", "Vinh", "V"],
    ["", "", ""],
  ])("%j → %j, %j", (fullName, shortName, initial) => {
    expect(shortNameOf(fullName)).toBe(shortName);
    expect(initialOf(fullName)).toBe(initial);
  });
});
