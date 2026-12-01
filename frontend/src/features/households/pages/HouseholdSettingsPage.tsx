import { zodResolver } from "@hookform/resolvers/zod";
import { Loader2Icon } from "lucide-react";
import { useState } from "react";
import { Controller, useForm } from "react-hook-form";
import type { z } from "zod";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { LoadingState } from "@/components/common/LoadingState";
import { PageHeader } from "@/components/common/PageHeader";
import { showSuccess } from "@/components/common/toast";
import { Button } from "@/components/ui/button";
import { Field, FieldDescription, FieldError, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { SwitchRow } from "@/features/households/components/SwitchRow";
import { useChangeHouseholdSettings, useHouseholdSettings } from "@/features/households/queries";
import {
  type SettingsFormValues,
  settingsFormSchema,
  settingsToFormValues,
  toChangeSettingsRequest,
} from "@/features/households/schemas";
import type { HouseholdSettingsResponse } from "@/features/households/types";
import { ApiError } from "@/lib/api-error";
import { setFieldErrors } from "@/lib/form-errors";

/** `/household/settings`: hai công tắc cài đặt hộ và hệ số quy đổi sào, chỉ Chủ hộ (UC-HH-02). */
export function HouseholdSettingsPage() {
  const settings = useHouseholdSettings();

  if (settings.isPending) {
    return <LoadingState variant="form" />;
  }

  if (settings.isError) {
    return <ErrorAlert error={settings.error} onRetry={() => void settings.refetch()} />;
  }

  return (
    <div className="flex flex-col gap-6">
      <PageHeader title="Cài đặt hộ" backTo="/more" />
      {/* Dựng lại form sau mỗi lần lưu hoặc tải lại, để giá trị và version luôn là bản mới nhất. */}
      <SettingsForm key={settings.data.version} settings={settings.data} onReload={() => void settings.refetch()} />
    </div>
  );
}

function SettingsForm({ settings, onReload }: { settings: HouseholdSettingsResponse; onReload: () => void }) {
  const changeSettings = useChangeHouseholdSettings();
  const [submitError, setSubmitError] = useState<unknown>(null);
  const form = useForm<SettingsFormValues, unknown, z.output<typeof settingsFormSchema>>({
    resolver: zodResolver(settingsFormSchema),
    defaultValues: settingsToFormValues(settings),
  });
  const isConflict = submitError instanceof ApiError && submitError.code === "CONCURRENCY_CONFLICT";

  function onSubmit(values: z.output<typeof settingsFormSchema>) {
    setSubmitError(null);
    changeSettings.mutate(toChangeSettingsRequest(values, settings.version), {
      onSuccess: () => showSuccess("Đã lưu cài đặt hộ."),
      // Lỗi hệ số sào gắn vào ô; lỗi khác hiện trên nút lưu, giữ nguyên dữ liệu đã nhập.
      onError: (error) => {
        if (!setFieldErrors(error, form.setError, ["saoAreaM2"])) {
          setSubmitError(error);
        }
      },
    });
  }

  return (
    <form noValidate onSubmit={form.handleSubmit(onSubmit)} className="flex flex-col gap-6">
      <div className="divide-y rounded-lg border px-4">
        <Controller
          name="allowNegativeStock"
          control={form.control}
          render={({ field }) => (
            <SwitchRow
              id="settings-negative-stock"
              label="Cho phép âm kho"
              description="Cho phép xuất kho khi tồn không đủ; tồn sẽ âm và có cảnh báo."
              checked={field.value}
              onCheckedChange={field.onChange}
            />
          )}
        />
        <Controller
          name="allowOverlappingSeasons"
          control={form.control}
          render={({ field }) => (
            <SwitchRow
              id="settings-overlapping-seasons"
              label="Cho phép mùa vụ chồng lấn"
              description="Cho phép tạo mùa vụ mới trên thửa đang có mùa vụ khác trùng thời gian."
              checked={field.value}
              onCheckedChange={field.onChange}
            />
          )}
        />
      </div>

      {/* FR-HH-10: để trống thì diện tích chỉ nhập, xem theo m². */}
      <Controller
        name="saoAreaM2"
        control={form.control}
        render={({ field, fieldState }) => (
          <Field data-invalid={fieldState.invalid}>
            <FieldLabel htmlFor="settings-sao-area">Diện tích 1 sào của hộ</FieldLabel>
            <div className="flex items-center gap-2">
              <span className="shrink-0 text-sm">1 sào =</span>
              <Input
                {...field}
                id="settings-sao-area"
                inputMode="decimal"
                autoComplete="off"
                placeholder="Ví dụ 360"
                className="max-w-40"
                aria-invalid={fieldState.invalid}
              />
              <span className="shrink-0 text-sm">m²</span>
            </div>
            <FieldDescription>
              Mỗi nơi tính sào khác nhau. Khai báo để nhập, xem diện tích thửa theo sào; để trống nếu chỉ dùng m².
            </FieldDescription>
            <FieldError errors={[fieldState.error]} />
          </Field>
        )}
      />

      {/* BR-GEN-11: thông tin hộ hoặc cài đặt vừa được sửa ở nơi khác; tải lại để thấy bản mới. */}
      {submitError !== null && (
        <ErrorAlert error={submitError} onRetry={isConflict ? onReload : undefined} retryLabel="Tải lại" />
      )}

      <Button type="submit" className="self-start" disabled={changeSettings.isPending || !form.formState.isDirty}>
        {changeSettings.isPending && <Loader2Icon data-icon="inline-start" className="animate-spin" />}
        Lưu cài đặt
      </Button>
    </form>
  );
}
