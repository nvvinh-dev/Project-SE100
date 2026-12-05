import { zodResolver } from "@hookform/resolvers/zod";
import { PlusIcon, Trash2Icon } from "lucide-react";
import { useEffect, useState } from "react";
import { type Control, Controller, useFieldArray, useForm, type UseFormReturn, useWatch } from "react-hook-form";
import { useNavigate, useSearchParams } from "react-router";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { FormActionBar } from "@/components/common/FormActionBar";
import { PageHeader } from "@/components/common/PageHeader";
import { showSuccess, showWarnings } from "@/components/common/toast";
import { MoneyInput } from "@/components/common/MoneyInput";
import { Button } from "@/components/ui/button";
import { Field, FieldDescription, FieldError, FieldGroup, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { SupplySelect } from "@/features/supplies/components/SupplySelect";
import { useCreateStockInLines, useSupply } from "@/features/supplies/queries";
import {
  emptyStockInLine,
  type StockInFormOutput,
  stockInFormSchema,
  type StockInFormValues,
  todayInVietnam,
  toStockInLinesRequest,
} from "@/features/supplies/schemas";
import { ApiError } from "@/lib/api-error";
import { unitLabels } from "@/lib/enum-labels";
import { formatMoney, parseDecimalInput } from "@/lib/format";

const lineFields = ["supplyId", "quantity", "unitCost", "note"] as const;

/**
 * `/stock/in`: nhập kho (Chủ hộ, TV+Kho), nhiều dòng vật tư chung ngày nhập (FR-SUP-03, FR-SUP-11).
 * Nhận `?supplyId=` để chọn sẵn vật tư ở dòng đầu.
 */
export function StockInPage() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const createLines = useCreateStockInLines();
  const [submitError, setSubmitError] = useState<unknown>(null);
  const form = useForm<StockInFormValues, unknown, StockInFormOutput>({
    resolver: zodResolver(stockInFormSchema),
    // Dòng đầu sinh requestId một lần khi mở form; bấm lưu lại vẫn gửi đúng mã đó (BR-GEN-10).
    defaultValues: { transactionDate: todayInVietnam(), lines: [emptyStockInLine(searchParams.get("supplyId") ?? "")] },
  });
  const lines = useFieldArray({ control: form.control, name: "lines", keyName: "key" });

  async function submit(values: StockInFormOutput) {
    setSubmitError(null);
    try {
      const { transactions, warnings } = await createLines.mutateAsync(toStockInLinesRequest(values));
      showSuccess(transactions.length === 1 ? "Đã nhập kho." : `Đã nhập kho ${transactions.length} vật tư.`);
      showWarnings(warnings);
      // Một vật tư thì về trang của vật tư đó; nhiều vật tư thì về danh sách để thấy tồn mới của cả lần nhập.
      void navigate(values.lines.length === 1 ? `/supplies/${values.lines[0].supplyId}` : "/supplies", { replace: true });
    } catch (error) {
      if (!setLineErrors(error, form)) {
        setSubmitError(error);
      }
    }
  }

  return (
    <div className="flex flex-col gap-6">
      <PageHeader title="Nhập kho" backTo="/supplies" />
      <form noValidate onSubmit={form.handleSubmit(submit)} className="flex flex-col gap-6">
        <FieldGroup>
          <Controller
            name="transactionDate"
            control={form.control}
            render={({ field, fieldState }) => (
              <Field data-invalid={fieldState.invalid}>
                <FieldLabel htmlFor="stock-in-date">
                  Ngày nhập
                  <RequiredMark />
                </FieldLabel>
                <Input {...field} id="stock-in-date" type="date" required aria-invalid={fieldState.invalid} />
                <FieldDescription>Áp dụng cho mọi dòng vật tư bên dưới.</FieldDescription>
                <FieldError errors={[fieldState.error]} />
              </Field>
            )}
          />
        </FieldGroup>

        <ol className="flex flex-col gap-4">
          {lines.fields.map((line, index) => (
            <StockInLineFields
              key={line.key}
              index={index}
              form={form}
              canRemove={lines.fields.length > 1}
              onRemove={() => lines.remove(index)}
            />
          ))}
        </ol>

        {/* Lỗi theo dòng nằm trong mảng `errors.lines[i]`; ở đây chỉ hiện lỗi của cả danh sách (chưa có dòng nào). */}
        <FieldError
          errors={[
            form.formState.errors.lines?.root ??
              (form.formState.errors.lines?.message ? form.formState.errors.lines : undefined),
          ]}
        />

        {/* BR-SUP-13: một lần mua ở đại lý ghi một lần; mỗi dòng một vật tư. */}
        <Button
          type="button"
          variant="outline"
          className="min-h-11 sm:self-start"
          onClick={() => lines.append(emptyStockInLine(), { focusName: `lines.${lines.fields.length}.supplyId` })}
        >
          <PlusIcon data-icon="inline-start" />
          Thêm dòng
        </Button>

        {submitError !== null && <ErrorAlert error={submitError} />}

        <FormActionBar
          backTo="/supplies"
          isDirty={form.formState.isDirty}
          submitLabel="Nhập kho"
          pending={createLines.isPending}
        />
      </form>
    </div>
  );
}

interface StockInLineFieldsProps {
  index: number;
  form: UseFormReturn<StockInFormValues, unknown, StockInFormOutput>;
  canRemove: boolean;
  onRemove: () => void;
}

/** Một dòng vật tư: vật tư, số lượng, đơn giá nhập (điền sẵn giá tham khảo), ghi chú. */
function StockInLineFields({ index, form, canRemove, onRemove }: StockInLineFieldsProps) {
  const control: Control<StockInFormValues, unknown, StockInFormOutput> = form.control;
  const supplyId = useWatch({ control, name: `lines.${index}.supplyId` });
  const quantity = useWatch({ control, name: `lines.${index}.quantity` });
  const unitCost = useWatch({ control, name: `lines.${index}.unitCost` });
  const supply = useSupply(supplyId);
  const unit = supply.data?.unit;
  const quantityValue = parseDecimalInput(quantity);
  const unitCostValue = parseDecimalInput(unitCost);
  const suggestedPrice = supply.data?.referencePrice;
  const prefix = `stock-in-${index}`;

  // Điền sẵn giá tham khảo khi đã tải xong vật tư; người dùng đã gõ đơn giá thì giữ nguyên.
  useEffect(() => {
    if (suggestedPrice !== undefined && !form.getFieldState(`lines.${index}.unitCost`).isDirty) {
      form.setValue(`lines.${index}.unitCost`, String(suggestedPrice).replace(".", ","));
    }
  }, [form, index, suggestedPrice, supplyId]);

  // Đơn giá gõ tay trước đó thuộc vật tư cũ nên bỏ đi khi đổi vật tư.
  function selectSupply(id: string) {
    form.setValue(`lines.${index}.supplyId`, id, { shouldDirty: true, shouldValidate: true });
    form.resetField(`lines.${index}.unitCost`, { defaultValue: "" });
  }

  return (
    <li className="flex flex-col gap-4 rounded-lg border p-4">
      <div className="flex items-center justify-between gap-2">
        <h2 className="text-sm font-semibold">Dòng {index + 1}</h2>
        {canRemove && (
          <Button type="button" variant="ghost" size="icon" aria-label={`Bỏ dòng ${index + 1}`} onClick={onRemove}>
            <Trash2Icon />
          </Button>
        )}
      </div>
      <FieldGroup>
        <Controller
          name={`lines.${index}.supplyId`}
          control={control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor={`${prefix}-supply`}>
                Vật tư
                <RequiredMark />
              </FieldLabel>
              <SupplySelect
                id={`${prefix}-supply`}
                value={field.value}
                onChange={selectSupply}
                status="Active"
                invalid={fieldState.invalid}
              />
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />

        <Controller
          name={`lines.${index}.quantity`}
          control={control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor={`${prefix}-quantity`}>
                Số lượng
                <RequiredMark />
              </FieldLabel>
              <div className="flex items-center gap-2">
                <Input
                  {...field}
                  id={`${prefix}-quantity`}
                  inputMode="decimal"
                  autoComplete="off"
                  required
                  aria-invalid={fieldState.invalid}
                />
                {unit && <span className="shrink-0 text-sm text-muted-foreground">{unitLabels[unit]}</span>}
              </div>
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />

        <Controller
          name={`lines.${index}.unitCost`}
          control={control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor={`${prefix}-unit-cost`}>
                Đơn giá nhập
                <RequiredMark />
              </FieldLabel>
              <MoneyInput {...field} id={`${prefix}-unit-cost`} required aria-invalid={fieldState.invalid} />
              {quantityValue !== null && unitCostValue !== null && (
                <FieldDescription>Thành tiền: {formatMoney(quantityValue * unitCostValue)}</FieldDescription>
              )}
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />

        <Controller
          name={`lines.${index}.note`}
          control={control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor={`${prefix}-note`}>Ghi chú</FieldLabel>
              <Textarea {...field} id={`${prefix}-note`} rows={2} aria-invalid={fieldState.invalid} />
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />
      </FieldGroup>
    </li>
  );
}

/**
 * Gắn lỗi của backend vào đúng dòng (BR-SUP-13): `VALIDATION_ERROR` có khóa `lines[i].<trường>`, `CATALOG_INACTIVE` có
 * `details.field`. Trả `false` khi không gắn được, trang hiện lỗi chung trên form.
 */
function setLineErrors(error: unknown, form: UseFormReturn<StockInFormValues, unknown, StockInFormOutput>): boolean {
  if (!(error instanceof ApiError)) {
    return false;
  }
  const errors: [string, string][] =
    error.code === "VALIDATION_ERROR"
      ? Object.entries(error.fieldErrors).flatMap(([key, messages]) => (messages[0] ? [[key, messages[0]] as [string, string]] : []))
      : error.code === "CATALOG_INACTIVE" && typeof error.details?.field === "string"
        ? [[error.details.field, error.message]]
        : [];

  let applied = false;
  for (const [key, message] of errors) {
    if (key === "transactionDate") {
      form.setError("transactionDate", { type: "server", message });
      applied = true;
      continue;
    }
    const match = /^lines\[(\d+)\]\.(\w+)$/.exec(key);
    const field = lineFields.find((name) => name === match?.[2]);
    if (match && field) {
      form.setError(`lines.${Number(match[1])}.${field}`, { type: "server", message });
      applied = true;
    }
  }
  return applied;
}

function RequiredMark() {
  return (
    <span aria-hidden className="text-destructive">
      *
    </span>
  );
}
