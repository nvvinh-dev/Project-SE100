import type { UseFormSetError } from "react-hook-form";
import { z } from "zod";
import type {
  CorrectSaleRequest,
  CreateCustomerRequest,
  CreatePaymentRequest,
  CreateSaleRequest,
  CustomerResponse,
  SaleResponse,
  UpdateCustomerRequest,
} from "@/features/sales/types";
import { todayInVietnam } from "@/features/supplies/schemas";
import { qualityGrades, recordStatuses, salesChannels } from "@/lib/enums";
import { setFieldErrors } from "@/lib/form-errors";
import { parseDecimalInput } from "@/lib/format";
import { normalizePhone, PHONE_INVALID_MESSAGE } from "@/lib/phone";

// Kiểm tra sớm trên form để báo lỗi ngay dưới ô; backend vẫn kiểm tra lại. Giới hạn theo cột trong database.

// Ô chọn giữ chuỗi ("" khi chưa chọn); kiểm tra thuộc enum rồi thu hẹp kiểu ở đầu ra.
export function oneOf<T extends string>(values: readonly T[], error: string) {
  return z.string().refine((value): value is T => (values as readonly string[]).includes(value), { error });
}

export function emptyToNull(text: string): string | null {
  return text === "" ? null : text;
}

export const customerFormSchema = z.object({
  name: z
    .string()
    .trim()
    .min(1, { error: "Vui lòng nhập tên khách hàng.", abort: true })
    .max(200, { error: "Tên khách hàng tối đa 200 ký tự." }),
  phone: z
    .string()
    .trim()
    .refine((text) => text === "" || normalizePhone(text) !== null, { error: PHONE_INVALID_MESSAGE }),
  note: z.string().trim(),
  status: oneOf(recordStatuses, "Vui lòng chọn tình trạng sử dụng."),
});

export type CustomerFormValues = z.input<typeof customerFormSchema>;
export type CustomerFormOutput = z.output<typeof customerFormSchema>;

export const emptyCustomerFormValues: CustomerFormValues = { name: "", phone: "", note: "", status: "Active" };

export function customerToFormValues(customer: CustomerResponse): CustomerFormValues {
  return {
    name: customer.name,
    phone: customer.phone ?? "",
    note: customer.note ?? "",
    status: customer.status,
  };
}

export function toCreateCustomerRequest(values: CustomerFormOutput): CreateCustomerRequest {
  return {
    name: values.name,
    phone: values.phone === "" ? null : normalizePhone(values.phone),
    note: emptyToNull(values.note),
    status: values.status,
  };
}

export function toUpdateCustomerRequest(values: CustomerFormOutput, version: number): UpdateCustomerRequest {
  return { ...toCreateCustomerRequest(values), version };
}

const customerFormFields = ["name", "phone", "note", "status"] as const satisfies readonly (keyof CustomerFormValues)[];

/** Gắn lỗi `VALIDATION_ERROR` vào từng ô; trả `false` khi không gắn được, trang hiện lỗi chung trên form. */
export function setCustomerFieldErrors(error: unknown, setError: UseFormSetError<CustomerFormValues>): boolean {
  return setFieldErrors(error, setError, customerFormFields);
}

// ---- Giao dịch bán ----

// Cột quantity numeric(18,3), unit_price numeric(18,4); số tiền thanh toán numeric(18,2).
const PAYMENT_AMOUNT_PATTERN = /^\d{1,16}(?:[.,]\d{1,2})?$/;
const SALE_QUANTITY_PATTERN = /^\d{1,15}(?:[.,]\d{1,3})?$/;
const UNIT_PRICE_PATTERN = /^\d{1,14}(?:[.,]\d{1,4})?$/;

// Không dùng `abort`: một ô bị dừng kiểm tra thì Zod bỏ luôn kiểm tra cấp form (khách hàng hoặc kênh bán).
export const saleFormSchema = z
  .object({
    seasonId: z.string().min(1, { error: "Vui lòng chọn mùa vụ." }),
    qualityGrade: oneOf(qualityGrades, "Vui lòng chọn loại chất lượng."),
    customerId: z.string(),
    channel: z.string().refine((value) => value === "" || (salesChannels as readonly string[]).includes(value), {
      error: "Kênh bán không hợp lệ.",
    }),
    channelOther: z.string().trim().max(200, { error: "Ghi chú kênh bán tối đa 200 ký tự." }),
    quantity: z
      .string()
      .trim()
      .min(1, { error: "Vui lòng nhập số lượng." })
      .refine((text) => parseDecimalInput(text) !== null, { error: "Số lượng phải là số, ví dụ 200 hoặc 200,5." })
      .refine((text) => (parseDecimalInput(text) ?? 0) > 0, { error: "Số lượng phải lớn hơn 0." })
      .refine((text) => SALE_QUANTITY_PATTERN.test(text), { error: "Số lượng tối đa 3 chữ số sau dấu phẩy." }),
    unitPrice: z
      .string()
      .trim()
      .min(1, { error: "Vui lòng nhập đơn giá." })
      .refine((text) => parseDecimalInput(text) !== null, { error: "Đơn giá phải là số, ví dụ 8500." })
      .refine((text) => (parseDecimalInput(text) ?? -1) >= 0, { error: "Đơn giá không được âm." })
      .refine((text) => UNIT_PRICE_PATTERN.test(text), { error: "Đơn giá tối đa 4 chữ số sau dấu phẩy." }),
    // BR-GEN-05: không sau hôm nay; không trước ngày bắt đầu mùa vụ do backend kiểm tra (BR-SAL-01).
    saleDate: z
      .string()
      .min(1, { error: "Vui lòng chọn ngày bán." })
      .refine((date) => date <= todayInVietnam(), { error: "Ngày bán không được sau hôm nay." }),
    note: z.string().trim(),
    harvestRecordIds: z.array(z.string()),
    // Công tắc "Khách trả ngay" (FR-SAL-10), chỉ có ở form tạo.
    payNow: z.boolean(),
    initialPaymentAmount: z.string().trim(),
  })
  // BR-SAL-01: có ít nhất khách hàng hoặc kênh bán.
  .refine((values) => values.customerId !== "" || values.channel !== "", {
    path: ["channel"],
    error: "Vui lòng chọn khách hàng hoặc kênh bán.",
  })
  // BR-SAL-08: 0 < số tiền <= thành tiền; backend vẫn kiểm tra lại.
  .superRefine((values, context) => {
    if (!values.payNow) {
      return;
    }
    const message = initialPaymentError(values.initialPaymentAmount, previewRevenue(values.quantity, values.unitPrice));
    if (message) {
      context.addIssue({ code: "custom", path: ["initialPaymentAmount"], message });
    }
  });

function initialPaymentError(text: string, revenue: number | null): string | null {
  if (text === "") {
    return "Vui lòng nhập số tiền khách trả.";
  }
  const amount = parseDecimalInput(text);
  if (amount === null) {
    return "Số tiền phải là số, ví dụ 500000.";
  }
  if (amount <= 0) {
    return "Số tiền phải lớn hơn 0.";
  }
  if (!PAYMENT_AMOUNT_PATTERN.test(text)) {
    return "Số tiền tối đa 2 chữ số sau dấu phẩy.";
  }
  if (revenue !== null && amount > revenue) {
    return "Số tiền khách trả không được vượt thành tiền.";
  }
  return null;
}

export type SaleFormValues = z.input<typeof saleFormSchema>;
export type SaleFormOutput = z.output<typeof saleFormSchema>;

/** Ô của form, theo thứ tự, để gắn lỗi `VALIDATION_ERROR` của backend. */
export const saleFormFields = [
  "seasonId",
  "qualityGrade",
  "customerId",
  "channel",
  "channelOther",
  "quantity",
  "unitPrice",
  "saleDate",
  "note",
  "harvestRecordIds",
  "initialPaymentAmount",
] as const satisfies readonly (keyof SaleFormValues)[];

/** Form trống; `grade` lấy từ `?grade=` khi đi từ nút "Bán" ở chi tiết phiếu thu hoạch. */
export function emptySaleFormValues(grade: string | null): SaleFormValues {
  return {
    seasonId: "",
    qualityGrade: grade && (qualityGrades as readonly string[]).includes(grade) ? grade : "",
    customerId: "",
    channel: "",
    channelOther: "",
    quantity: "",
    unitPrice: "",
    saleDate: todayInVietnam(),
    note: "",
    harvestRecordIds: [],
    payNow: false,
    initialPaymentAmount: "",
  };
}

export function toCreateSaleRequest(values: SaleFormOutput, requestId: string): CreateSaleRequest {
  const channel = salesChannels.find((value) => value === values.channel) ?? null;
  return {
    requestId,
    seasonId: values.seasonId,
    customerId: emptyToNull(values.customerId),
    channel,
    // Ghi chú kênh chỉ có nghĩa với kênh "Khác".
    channelOther: channel === "Other" ? emptyToNull(values.channelOther) : null,
    qualityGrade: values.qualityGrade,
    // Schema đã bảo đảm số hợp lệ.
    quantity: parseDecimalInput(values.quantity) ?? 0,
    unitPrice: parseDecimalInput(values.unitPrice) ?? 0,
    saleDate: values.saleDate,
    note: emptyToNull(values.note),
    harvestRecordIds: values.harvestRecordIds,
    // Schema đã bảo đảm số tiền hợp lệ khi bật "Khách trả ngay".
    ...(values.payNow && { initialPayment: { amount: parseDecimalInput(values.initialPaymentAmount) ?? 0, note: null } }),
  };
}

/** Thành tiền tính sẵn trên form: số lượng × đơn giá, làm tròn 2 chữ số như backend; `null` khi chưa nhập đủ. */
export function previewRevenue(quantityText: string, unitPriceText: string): number | null {
  const quantity = parseDecimalInput(quantityText.trim());
  const unitPrice = parseDecimalInput(unitPriceText.trim());
  if (quantity === null || unitPrice === null || quantity <= 0 || unitPrice < 0) {
    return null;
  }
  return Math.round(quantity * unitPrice * 100) / 100;
}

/** Điền form điều chỉnh từ giao dịch đang có; số dùng dấu phẩy thập phân như người dùng quen gõ. */
export function saleToFormValues(sale: SaleResponse): SaleFormValues {
  return {
    seasonId: sale.seasonId,
    qualityGrade: sale.qualityGrade,
    customerId: sale.customerId ?? "",
    channel: sale.channel ?? "",
    channelOther: sale.channelOther ?? "",
    quantity: String(sale.quantity).replace(".", ","),
    unitPrice: String(sale.unitPrice).replace(".", ","),
    saleDate: sale.saleDate,
    note: sale.note ?? "",
    harvestRecordIds: sale.harvestLinks.map((link) => link.harvestRecordId),
    // Điều chỉnh không ghi thanh toán; thanh toán ghi riêng ở chi tiết giao dịch.
    payNow: false,
    initialPaymentAmount: "",
  };
}

export function toCorrectSaleRequest(values: SaleFormOutput, reason: string, version: number): CorrectSaleRequest {
  // BR-SAL-03: không đổi mùa vụ, nên yêu cầu điều chỉnh không có mùa vụ, requestId.
  const data = toCreateSaleRequest(values, "");
  return {
    customerId: data.customerId,
    channel: data.channel,
    channelOther: data.channelOther,
    qualityGrade: data.qualityGrade,
    quantity: data.quantity,
    unitPrice: data.unitPrice,
    saleDate: data.saleDate,
    note: data.note,
    harvestRecordIds: data.harvestRecordIds,
    reason,
    version,
  };
}

// ---- Thanh toán ----

/** Hộp thoại ghi thanh toán; `outstanding` là công nợ còn lại để báo sớm khi vượt (BR-SAL-06). */
export function paymentFormSchema(outstanding: number) {
  return z.object({
    amount: z
      .string()
      .trim()
      .min(1, { error: "Vui lòng nhập số tiền." })
      .refine((text) => parseDecimalInput(text) !== null, { error: "Số tiền phải là số, ví dụ 500000." })
      .refine((text) => (parseDecimalInput(text) ?? 0) > 0, { error: "Số tiền phải lớn hơn 0." })
      .refine((text) => PAYMENT_AMOUNT_PATTERN.test(text), { error: "Số tiền tối đa 2 chữ số sau dấu phẩy." })
      .refine((text) => (parseDecimalInput(text) ?? 0) <= outstanding, {
        error: "Số tiền vượt công nợ còn lại.",
      }),
    // BR-SAL-06: được trước ngày bán (tiền cọc), không được sau hôm nay.
    paymentDate: z
      .string()
      .min(1, { error: "Vui lòng chọn ngày nhận tiền." })
      .refine((date) => date <= todayInVietnam(), { error: "Ngày nhận tiền không được sau hôm nay." }),
    note: z.string().trim(),
  });
}

export type PaymentFormValues = z.input<ReturnType<typeof paymentFormSchema>>;
export type PaymentFormOutput = z.output<ReturnType<typeof paymentFormSchema>>;

export const paymentFormFields = ["amount", "paymentDate", "note"] as const satisfies readonly (keyof PaymentFormValues)[];

export function toCreatePaymentRequest(values: PaymentFormOutput, saleId: string, requestId: string): CreatePaymentRequest {
  return {
    requestId,
    saleId,
    amount: parseDecimalInput(values.amount) ?? 0,
    paymentDate: values.paymentDate,
    note: emptyToNull(values.note),
  };
}
