import { unitLabels } from "@/lib/enum-labels";
import type { Unit } from "@/lib/enums";

// Khoảng trắng không ngắt dòng giữa số và đơn vị, để "12,5 kg" không bị tách hai dòng trên màn hình hẹp.
const NBSP = " ";
const VIETNAM_TIME_ZONE = "Asia/Ho_Chi_Minh";
const SQUARE_METERS_PER_HECTARE = 10_000;

// VND hiển thị tới đồng; signDisplay "negative" để số âm làm tròn về 0 không hiện "-0 ₫".
const moneyFormat = new Intl.NumberFormat("vi-VN", { style: "currency", currency: "VND", signDisplay: "negative" });
// Số chữ số lẻ tối đa theo kiểu cột trong database: số lượng 3, diện tích m² 2.
const quantityFormat = new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 3 });
const areaM2Format = new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 2 });
const areaHaFormat = new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 4 });
// Sào chỉ để người dùng hình dung, số liệu gốc vẫn là m² nên 2 chữ số lẻ là đủ.
const areaSaoFormat = new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 2 });
const dateTimeFormat = new Intl.DateTimeFormat("vi-VN", {
  timeZone: VIETNAM_TIME_ZONE,
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
  hour: "2-digit",
  minute: "2-digit",
  hourCycle: "h23",
});

const DATE_ONLY = /^(\d{4})-(\d{2})-(\d{2})$/;
// Một dấu thập phân "," hoặc ".", không có dấu phân cách hàng nghìn.
const DECIMAL_INPUT = /^-?\d+(?:[.,]\d+)?$/;

/** `1250000` → `1.250.000 ₫`. */
export function formatMoney(amount: number): string {
  return moneyFormat.format(amount);
}

/** `(12.5, "Kilogram")` → `12,5 kg`. */
export function formatQuantity(value: number, unit: Unit): string {
  return `${quantityFormat.format(value)}${NBSP}${unitLabels[unit]}`;
}

/**
 * Diện tích lưu bằng m²: `1500` → `1.500 m²`; báo cáo năng suất dùng `"ha"`: `0,15 ha`;
 * theo sào của hộ (FR-HH-10) truyền hệ số "1 sào = bao nhiêu m²": `(1500, { saoAreaM2: 360 })` → `4,17 sào`.
 */
export function formatArea(areaM2: number, unit: "m2" | "ha" | { saoAreaM2: number } = "m2"): string {
  if (unit === "ha") {
    return `${areaHaFormat.format(areaM2 / SQUARE_METERS_PER_HECTARE)}${NBSP}ha`;
  }
  if (typeof unit === "object") {
    return `${areaSaoFormat.format(areaM2 / unit.saoAreaM2)}${NBSP}sào`;
  }
  return `${areaM2Format.format(areaM2)}${NBSP}m²`;
}

/**
 * Ngày nghiệp vụ backend gửi dạng `yyyy-MM-dd` → `dd/MM/yyyy`.
 * Tách chuỗi, không qua `Date`, để ngày không bị lệch theo múi giờ của máy.
 */
export function formatDate(date: string): string {
  const match = DATE_ONLY.exec(date);
  if (!match) {
    return date;
  }
  const [, year, month, day] = match;
  return `${day}/${month}/${year}`;
}

const weekdayFormat = new Intl.DateTimeFormat("vi-VN", { timeZone: VIETNAM_TIME_ZONE, weekday: "long" });
const dayMonthYearFormat = new Intl.DateTimeFormat("vi-VN", {
  timeZone: VIETNAM_TIME_ZONE,
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
});

/**
 * Ngày của một thời điểm theo giờ Việt Nam kèm thứ, ví dụ `Thứ Bảy, 26/09/2026` ở đầu trang "Hôm nay".
 * Theo giờ Việt Nam, không theo múi giờ của máy: 0 giờ tới 7 giờ sáng ở Việt Nam thì ngày UTC vẫn là hôm qua.
 */
export function formatWeekdayDate(instant: Date): string {
  return `${weekdayFormat.format(instant)}, ${dayMonthYearFormat.format(instant)}`;
}

const vietnamHourFormat = new Intl.DateTimeFormat("en-GB", { timeZone: VIETNAM_TIME_ZONE, hour: "numeric", hourCycle: "h23" });

/** Lời chào theo buổi, tính theo giờ Việt Nam: trước 11 giờ "Chào buổi sáng", trước 14 giờ "buổi trưa", trước 18 giờ "buổi chiều", còn lại "buổi tối". */
export function greetingOf(instant: Date): string {
  const hour = Number(vietnamHourFormat.format(instant));
  if (hour < 11) return "Chào buổi sáng";
  if (hour < 14) return "Chào buổi trưa";
  if (hour < 18) return "Chào buổi chiều";
  return "Chào buổi tối";
}

/** Tên gọi trong họ tên tiếng Việt là chữ cuối: `Nguyễn Văn An` → `An`. */
export function shortNameOf(fullName: string): string {
  const words = fullName.trim().split(/\s+/);
  return words[words.length - 1] ?? "";
}

/** Chữ cái đầu của tên gọi, viết hoa, cho ảnh đại diện khi chưa có ảnh: `Nguyễn Văn đức` → `Đ`. */
export function initialOf(fullName: string): string {
  const first = Array.from(shortNameOf(fullName).normalize("NFC"))[0] ?? "";
  return first.toLocaleUpperCase("vi-VN");
}

// "en-CA" in ngày đúng dạng yyyy-MM-dd của ô <input type="date"> và của API.
const isoDateFormat = new Intl.DateTimeFormat("en-CA", { timeZone: VIETNAM_TIME_ZONE });

/** Ngày hôm nay theo giờ Việt Nam dạng `yyyy-MM-dd`, không theo múi giờ của máy (BR-GEN-05). */
export function todayInVietnam(now: Date = new Date()): string {
  return isoDateFormat.format(now);
}

/** Thời điểm ISO 8601 UTC → `dd/MM/yyyy HH:mm` theo giờ Việt Nam, không phụ thuộc múi giờ của máy. */
export function formatDateTime(instant: string): string {
  const value = new Date(instant);
  if (Number.isNaN(value.getTime())) {
    return instant;
  }
  // vi-VN in giờ trước ngày ("14:30 26/09/2026"), nên ghép lại từng phần theo thứ tự quy ước.
  const parts = Object.fromEntries(dateTimeFormat.formatToParts(value).map((part) => [part.type, part.value]));
  return `${parts.day}/${parts.month}/${parts.year} ${parts.hour}:${parts.minute}`;
}

/** Thửa luôn kèm vị trí để người dùng nhận ra ruộng nào: `TD001 (Ruộng sau nhà)`; thửa không có vị trí thì chỉ mã. */
export function formatPlotName(code: string, locationDescription?: string | null): string {
  const location = locationDescription?.trim();
  return location ? `${code} (${location})` : code;
}

export interface SeasonNameParts {
  cropName: string;
  plotCode: string;
  plotLocationDescription?: string | null;
  /** Ngày bắt đầu `yyyy-MM-dd`; cần khi có `withStartDate`. */
  startDate?: string;
}

/**
 * Tên mùa vụ, cây trước, thửa sau: `Lúa ST25 · TD001 (Ruộng sau nhà)`.
 * Ô chọn mùa vụ thêm ngày bắt đầu để phân biệt các vụ cùng cây cùng thửa: `... · 01/11/2026`.
 */
export function formatSeasonName(season: SeasonNameParts, options: { withStartDate?: boolean } = {}): string {
  const name = `${season.cropName} · ${formatPlotName(season.plotCode, season.plotLocationDescription)}`;
  return options.withStartDate && season.startDate ? `${name} · ${formatDate(season.startDate)}` : name;
}

/**
 * Đọc số người dùng gõ vào ô số thập phân: nhận cả `,` và `.` làm dấu thập phân.
 * Trả `null` khi ô trống hoặc không phải số; khoảng giá trị do schema của form kiểm tra.
 */
export function parseDecimalInput(text: string): number | null {
  const value = text.trim();
  if (!DECIMAL_INPUT.test(value)) {
    return null;
  }
  return Number(value.replace(",", "."));
}
