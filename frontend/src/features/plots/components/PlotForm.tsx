import { zodResolver } from "@hookform/resolvers/zod";
import { type ReactNode, useState } from "react";
import { Controller, useForm, type UseFormSetError, useWatch } from "react-hook-form";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { FormActionBar } from "@/components/common/FormActionBar";
import { Field, FieldDescription, FieldError, FieldGroup, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { NativeSelect, NativeSelectOption } from "@/components/ui/native-select";
import { Textarea } from "@/components/ui/textarea";
import {
  areaInputToM2,
  type AreaInputUnit,
  areaM2ToInput,
  isValidAreaInput,
  type PlotFormOutput,
  plotFormSchema,
  type PlotFormValues,
} from "@/features/plots/schemas";
import { recordStatusLabels, soilTypeLabels, waterSourceLabels } from "@/lib/enum-labels";
import { recordStatuses, soilTypes, waterSources } from "@/lib/enums";
import { formatArea } from "@/lib/format";

/** Kết quả gửi form: có lỗi thì form hiện lỗi đó và giữ nguyên dữ liệu đã nhập (NFR-09). */
export type PlotFormSubmit = (
  values: PlotFormOutput,
  setError: UseFormSetError<PlotFormValues>,
) => Promise<{ error: unknown } | void>;

interface PlotFormProps {
  mode: "create" | "edit";
  defaultValues: PlotFormValues;
  /** Hệ số sào của hộ (FR-HH-10): có thì cho chọn nhập diện tích theo sào, `null` thì chỉ nhập m². */
  saoAreaM2: number | null;
  onSubmit: PlotFormSubmit;
  pending: boolean;
  backTo: string;
  /** Nội dung riêng của trang đặt trên nút lưu, ví dụ báo dữ liệu đã bị người khác thay đổi kèm nút tải lại. */
  notice?: ReactNode;
}

/** Form tạo, sửa thửa đất (mẫu trang form): một cột, nhãn trên ô, ô bắt buộc có `*` đỏ, thanh nút dính đáy. */
export function PlotForm({ mode, defaultValues, saoAreaM2, onSubmit, pending, backTo, notice }: PlotFormProps) {
  const [submitError, setSubmitError] = useState<unknown>(null);
  const form = useForm<PlotFormValues, unknown, PlotFormOutput>({
    resolver: zodResolver(plotFormSchema(mode)),
    defaultValues,
  });
  // Theo dõi để hiện ô ghi chú khi chọn "Khác".
  const soilType = useWatch({ control: form.control, name: "soilType" });
  const waterSource = useWatch({ control: form.control, name: "waterSource" });
  // Theo dõi để hiện diện tích đổi sang đơn vị còn lại ngay dưới ô.
  const areaText = useWatch({ control: form.control, name: "areaM2" });
  const areaUnit = useWatch({ control: form.control, name: "areaUnit" });
  // Số m² chính xác ứng với chữ vừa quy đổi vào ô lúc đổi đơn vị. Số sào làm tròn 2 chữ số lẻ, nên ô còn đúng chữ đó
  // (người dùng chưa sửa) thì dùng lại số m² này, để đổi qua lại hay lưu không làm diện tích lệch đi.
  const [convertedArea, setConvertedArea] = useState<{ text: string; unit: AreaInputUnit; areaM2: number } | null>(null);

  function exactAreaM2(text: string, unit: AreaInputUnit): number | null {
    return convertedArea !== null && convertedArea.text === text && convertedArea.unit === unit
      ? convertedArea.areaM2
      : areaInputToM2(text, unit, saoAreaM2);
  }

  const areaHint = areaConversionHint(exactAreaM2(areaText, areaUnit), areaUnit, saoAreaM2);

  function changeAreaUnit(unit: AreaInputUnit) {
    const { areaM2: text, areaUnit: from } = form.getValues();
    // Chỉ quy đổi số hợp lệ: số sai định dạng (ví dụ 3 chữ số lẻ) mà quy đổi thì ô đổi sang số hợp lệ nhưng lúc lưu vẫn gửi số
    // sai, lỗi lại hiện dưới ô đang ghi đơn vị khác.
    const areaM2 = isValidAreaInput(text) ? exactAreaM2(text, from) : null;
    const converted = areaM2 === null ? null : areaM2ToInput(areaM2, unit, saoAreaM2);
    form.setValue("areaUnit", unit);
    // Ô chưa phải số hợp lệ thì chỉ đổi đơn vị, giữ nguyên chữ đang gõ để kiểm tra báo lỗi đúng chữ đó.
    if (areaM2 !== null && converted !== null) {
      form.setValue("areaM2", converted, { shouldValidate: form.formState.isSubmitted });
      setConvertedArea({ text: converted, unit, areaM2 });
    }
  }

  async function submit(values: PlotFormOutput) {
    setSubmitError(null);
    const areaM2 = exactAreaM2(values.areaM2, values.areaUnit);
    // Gửi theo m² chính xác; các trang đổi ra request bằng areaInputToM2 nên đưa về đơn vị m².
    const result = await onSubmit(
      areaM2 === null ? values : { ...values, areaM2: String(areaM2), areaUnit: "m2" },
      form.setError,
    );
    if (result) {
      setSubmitError(result.error);
    }
  }

  return (
    <form noValidate onSubmit={form.handleSubmit(submit)} className="flex flex-col gap-6">
      <FieldGroup>
        <Controller
          name="code"
          control={form.control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor="plot-code">
                Mã thửa
                {mode === "edit" && <RequiredMark />}
              </FieldLabel>
              <Input {...field} id="plot-code" autoComplete="off" aria-invalid={fieldState.invalid} />
              {mode === "create" && <FieldDescription>Để trống thì hệ thống tự đặt mã, ví dụ TD001.</FieldDescription>}
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />

        <Controller
          name="areaM2"
          control={form.control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor="plot-area">
                Diện tích
                <RequiredMark />
              </FieldLabel>
              <div className="flex items-center gap-2">
                <Input
                  {...field}
                  id="plot-area"
                  inputMode="decimal"
                  autoComplete="off"
                  required
                  aria-invalid={fieldState.invalid}
                />
                {saoAreaM2 === null ? (
                  <span className="shrink-0 text-sm text-muted-foreground">m²</span>
                ) : (
                  <Controller
                    name="areaUnit"
                    control={form.control}
                    render={({ field: unitField }) => (
                      <NativeSelect
                        {...unitField}
                        onChange={(event) => changeAreaUnit(event.target.value as AreaInputUnit)}
                        aria-label="Đơn vị diện tích"
                        className="w-24 shrink-0"
                      >
                        <NativeSelectOption value="m2">m²</NativeSelectOption>
                        <NativeSelectOption value="sao">sào</NativeSelectOption>
                      </NativeSelect>
                    )}
                  />
                )}
              </div>
              {areaHint !== null && <FieldDescription>{areaHint}</FieldDescription>}
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />

        <Controller
          name="locationDescription"
          control={form.control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor="plot-location">Vị trí</FieldLabel>
              <Input {...field} id="plot-location" placeholder="Ví dụ: sau nhà, cạnh kênh" aria-invalid={fieldState.invalid} />
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />

        <Controller
          name="soilType"
          control={form.control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor="plot-soil-type">
                Loại đất
                <RequiredMark />
              </FieldLabel>
              <NativeSelect {...field} id="plot-soil-type" className="w-full" required aria-invalid={fieldState.invalid}>
                <NativeSelectOption value="" disabled>
                  Chọn loại đất
                </NativeSelectOption>
                {soilTypes.map((value) => (
                  <NativeSelectOption key={value} value={value}>
                    {soilTypeLabels[value]}
                  </NativeSelectOption>
                ))}
              </NativeSelect>
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />

        {/* Chọn "Khác" thì có ô ghi chú tự do đi kèm. */}
        {soilType === "Other" && (
          <Controller
            name="soilTypeOther"
            control={form.control}
            render={({ field, fieldState }) => (
              <Field data-invalid={fieldState.invalid}>
                <FieldLabel htmlFor="plot-soil-type-other">Loại đất khác</FieldLabel>
                <Input {...field} id="plot-soil-type-other" aria-invalid={fieldState.invalid} />
                <FieldError errors={[fieldState.error]} />
              </Field>
            )}
          />
        )}

        <Controller
          name="waterSource"
          control={form.control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor="plot-water-source">
                Nguồn nước
                <RequiredMark />
              </FieldLabel>
              <NativeSelect {...field} id="plot-water-source" className="w-full" required aria-invalid={fieldState.invalid}>
                <NativeSelectOption value="" disabled>
                  Chọn nguồn nước
                </NativeSelectOption>
                {waterSources.map((value) => (
                  <NativeSelectOption key={value} value={value}>
                    {waterSourceLabels[value]}
                  </NativeSelectOption>
                ))}
              </NativeSelect>
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />

        {waterSource === "Other" && (
          <Controller
            name="waterSourceOther"
            control={form.control}
            render={({ field, fieldState }) => (
              <Field data-invalid={fieldState.invalid}>
                <FieldLabel htmlFor="plot-water-source-other">Nguồn nước khác</FieldLabel>
                <Input {...field} id="plot-water-source-other" aria-invalid={fieldState.invalid} />
                <FieldError errors={[fieldState.error]} />
              </Field>
            )}
          />
        )}

        {/* FR-PLOT-02: thửa không xóa được, chỉ chuyển sang ngừng sử dụng khi sửa. */}
        {mode === "edit" && (
          <Controller
            name="status"
            control={form.control}
            render={({ field, fieldState }) => (
              <Field data-invalid={fieldState.invalid}>
                <FieldLabel htmlFor="plot-status">
                  Tình trạng sử dụng
                  <RequiredMark />
                </FieldLabel>
                <NativeSelect {...field} id="plot-status" className="w-full" required aria-invalid={fieldState.invalid}>
                  {recordStatuses.map((value) => (
                    <NativeSelectOption key={value} value={value}>
                      {recordStatusLabels[value]}
                    </NativeSelectOption>
                  ))}
                </NativeSelect>
                <FieldError errors={[fieldState.error]} />
              </Field>
            )}
          />
        )}

        <Controller
          name="note"
          control={form.control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor="plot-note">Ghi chú</FieldLabel>
              <Textarea {...field} id="plot-note" rows={3} aria-invalid={fieldState.invalid} />
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />
      </FieldGroup>

      {submitError !== null && <ErrorAlert error={submitError} />}
      {notice}

      <FormActionBar
        backTo={backTo}
        isDirty={form.formState.isDirty}
        submitLabel="Lưu thửa đất"
        pending={pending}
      />
    </form>
  );
}

function RequiredMark() {
  return (
    <span aria-hidden className="text-destructive">
      *
    </span>
  );
}

/**
 * Dòng quy đổi dưới ô diện tích để người dùng soát lại: luôn có số ha (người dùng quen nghĩ theo ha hơn m²);
 * hộ có hệ số sào (FR-HH-10) thì thêm đơn vị còn lại: nhập sào hiện số m² sẽ lưu, nhập m² hiện số sào.
 * Ô chưa phải số thì không hiện.
 */
function areaConversionHint(areaM2: number | null, unit: AreaInputUnit, saoAreaM2: number | null): string | null {
  if (areaM2 === null || areaM2 <= 0) {
    return null;
  }
  const hectare = `≈ ${formatArea(areaM2, "ha")}`;
  if (saoAreaM2 === null) {
    return hectare;
  }
  const other = unit === "sao" ? formatArea(areaM2) : formatArea(areaM2, { saoAreaM2 });
  return `= ${other} · ${hectare}`;
}
