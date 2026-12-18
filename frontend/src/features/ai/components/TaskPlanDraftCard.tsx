import { Loader2Icon, SparklesIcon, Trash2Icon } from "lucide-react";
import { useState } from "react";
import { Link, useNavigate } from "react-router";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { PermissionGate } from "@/components/common/PermissionGate";
import { showSuccess } from "@/components/common/toast";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, FieldError, FieldGroup, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { NativeSelect, NativeSelectOption } from "@/components/ui/native-select";
import { Textarea } from "@/components/ui/textarea";
import { getAIBlock } from "@/features/ai/ai-availability";
import { AIBlockedAlert } from "@/features/ai/components/AIBlockedAlert";
import { AIGeneratedLabel } from "@/features/ai/components/AIGeneratedLabel";
import { AIQuotaText } from "@/features/ai/components/AIQuotaText";
import { useAIQuota, useCreateTaskPlanDraft } from "@/features/ai/queries";
import type { TaskPlanDraftItem } from "@/features/ai/types";
import { useCreateFarmTask } from "@/features/farm-tasks/queries";
import {
  farmTaskFormSchema,
  type FarmTaskFormValues,
  getEmptyFarmTaskFormValues,
  toCreateFarmTaskRequest,
} from "@/features/farm-tasks/schemas";
import { formatFarmTaskTitle } from "@/features/farm-tasks/task-format";
import { ACCESS, canAccess } from "@/lib/auth/access";
import { useCurrentUser } from "@/lib/auth/use-current-user";
import { farmTaskTypeLabels, unitLabels } from "@/lib/enum-labels";
import { type FarmTaskType, farmTaskTypes, type Unit } from "@/lib/enums";
import { formatDate } from "@/lib/format";

interface TaskPlanDraftCardProps {
  /** Mùa vụ đang chọn ở form; rỗng thì chưa gợi ý được. */
  seasonId: string;
  /** Trang mở ra khi bấm "Xong". */
  backTo: string;
  /** Đang xem danh sách gợi ý hay không, để trang ẩn form tạo một công việc. */
  onReviewingChange: (reviewing: boolean) => void;
}

interface DraftRow {
  key: number;
  /** Cùng kiểu với form tạo công việc, để kiểm tra và gửi đúng như nhập tay (BR-AI-03). */
  values: FarmTaskFormValues;
  supplyLabels: Record<string, { name: string; unit: Unit }>;
  selected: boolean;
  editing: boolean;
  created: boolean;
  /** Ô nhập chưa hợp lệ, báo trước khi gửi. */
  invalidMessage: string | null;
  /** Lỗi máy chủ trả về khi tạo công việc này. */
  error: unknown;
}

/** Nút và danh sách "Gợi ý lịch bằng AI" ở `/tasks/new` (FR-AI-04); tự ẩn với người không phải Chủ hộ. */
export function TaskPlanDraftCard(props: TaskPlanDraftCardProps) {
  const currentUser = useCurrentUser();
  const allowed = currentUser.data !== undefined && canAccess(currentUser.data, ACCESS.owner);

  return (
    <PermissionGate allowed={allowed}>
      <TaskPlanDraftContent {...props} />
    </PermissionGate>
  );
}

function toRow(item: TaskPlanDraftItem, key: number, seasonId: string): DraftRow {
  return {
    key,
    values: {
      ...getEmptyFarmTaskFormValues(seasonId),
      type: item.type,
      typeOther: item.typeOther ?? "",
      scheduledDate: item.scheduledDate,
      note: item.note ?? "",
      supplies: item.supplies.map((s) => ({
        supplyId: s.supplyId,
        plannedQuantity: s.plannedQuantity !== null ? String(s.plannedQuantity).replace(".", ",") : "",
      })),
    },
    supplyLabels: Object.fromEntries(item.supplies.map((s) => [s.supplyId, { name: s.supplyName, unit: s.unit }])),
    selected: true,
    editing: false,
    created: false,
    invalidMessage: null,
    error: null,
  };
}

function TaskPlanDraftContent({ seasonId, backTo, onReviewingChange }: TaskPlanDraftCardProps) {
  const navigate = useNavigate();
  const quota = useAIQuota();
  const draft = useCreateTaskPlanDraft();
  const createTask = useCreateFarmTask();
  const [rows, setRows] = useState<DraftRow[]>([]);
  const [saving, setSaving] = useState(false);

  const block = getAIBlock(quota.data, draft.error);
  const otherError = draft.isError && block === null ? draft.error : null;
  const selectedCount = rows.filter((row) => row.selected && !row.created).length;
  const createdCount = rows.filter((row) => row.created).length;

  function updateRow(key: number, patch: Partial<DraftRow>) {
    setRows((current) => current.map((row) => (row.key === key ? { ...row, ...patch } : row)));
  }

  function suggest() {
    draft.mutate(
      { seasonId },
      {
        onSuccess: (response) => {
          setRows(response.tasks.map((item, index) => toRow(item, index, seasonId)));
          onReviewingChange(response.tasks.length > 0);
        },
      },
    );
  }

  function discard() {
    setRows([]);
    draft.reset();
    onReviewingChange(false);
  }

  async function createSelected() {
    setSaving(true);
    let count = 0;
    // Tạo lần lượt; công việc lỗi báo ngay ở dòng đó, các công việc đã tạo giữ nguyên.
    for (const row of rows.filter((r) => r.selected && !r.created)) {
      const parsed = farmTaskFormSchema().safeParse(row.values);
      if (!parsed.success) {
        updateRow(row.key, { invalidMessage: parsed.error.issues[0].message, error: null, editing: true });
        continue;
      }
      try {
        await createTask.mutateAsync(toCreateFarmTaskRequest(parsed.data));
        updateRow(row.key, { created: true, selected: false, editing: false, error: null });
        count += 1;
      } catch (error) {
        updateRow(row.key, { error });
      }
    }
    setSaving(false);
    if (count > 0) {
      showSuccess(`Đã tạo ${count} công việc`);
    }
  }

  return (
    <section className="flex flex-col gap-3 rounded-lg border bg-card p-3">
      <h2 className="flex items-center gap-2 text-sm font-semibold">
        <SparklesIcon className="size-4" aria-hidden />
        Gợi ý lịch bằng AI
      </h2>

      {rows.length === 0 ? (
        <>
          <p className="text-sm text-muted-foreground">
            {seasonId
              ? "AI gợi ý lịch công việc từ thông tin tham khảo của cây và các mùa trước cùng cây. Xem, sửa rồi mới tạo."
              : "Chọn mùa vụ ở dưới để AI gợi ý lịch công việc."}
          </p>
          {draft.isSuccess && !draft.data.hasSourceData && (
            <p className="rounded-md bg-amber-50 p-2 text-sm text-amber-900">
              Chưa có dữ liệu để gợi ý: cây chưa có thông tin tham khảo và hộ chưa có công việc của mùa trước cùng cây.{" "}
              <Link to="/crops" className="inline-flex min-h-11 items-center font-medium underline">
                Mở danh mục cây trồng
              </Link>
            </p>
          )}
          {draft.isSuccess && draft.data.hasSourceData && (
            <p className="rounded-md bg-amber-50 p-2 text-sm text-amber-900">
              AI chưa tìm thấy công việc nào phù hợp để gợi ý cho mùa vụ này.
            </p>
          )}
          {block && <AIBlockedAlert block={block} onRetry={() => draft.reset()} />}
          {otherError && <ErrorAlert error={otherError} />}
          <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
            <AIQuotaText />
            <Button
              type="button"
              variant="outline"
              className="h-11"
              disabled={seasonId === "" || block !== null || draft.isPending}
              onClick={suggest}
            >
              {draft.isPending && <Loader2Icon data-icon="inline-start" className="animate-spin" />}
              Gợi ý lịch bằng AI
            </Button>
          </div>
        </>
      ) : (
        <>
          <AIGeneratedLabel />
          <p className="text-sm">
            Đây là gợi ý, chưa có công việc nào được tạo cho tới khi bấm nút ở cuối danh sách. Bỏ chọn hoặc sửa từng việc trước
            khi tạo.
          </p>
          <ul className="flex flex-col gap-2">
            {rows.map((row) => (
              <DraftRowItem key={row.key} row={row} disabled={saving} onChange={(patch) => updateRow(row.key, patch)} />
            ))}
          </ul>
          <div className="flex flex-col gap-2 sm:flex-row-reverse">
            <Button
              type="button"
              className="h-11"
              disabled={saving || selectedCount === 0}
              onClick={() => void createSelected()}
            >
              {saving && <Loader2Icon data-icon="inline-start" className="animate-spin" />}
              Tạo các công việc đã chọn ({selectedCount})
            </Button>
            <Button
              type="button"
              variant="outline"
              className="h-11"
              disabled={saving}
              onClick={() => (createdCount > 0 ? void navigate(backTo) : discard())}
            >
              {createdCount > 0 ? "Xong" : "Bỏ gợi ý"}
            </Button>
          </div>
        </>
      )}
    </section>
  );
}

interface DraftRowItemProps {
  row: DraftRow;
  disabled: boolean;
  onChange: (patch: Partial<DraftRow>) => void;
}

function DraftRowItem({ row, disabled, onChange }: DraftRowItemProps) {
  const { values } = row;
  const id = `task-plan-${row.key}`;
  const title = formatFarmTaskTitle({ type: values.type, typeOther: values.typeOther });

  function setValues(patch: Partial<FarmTaskFormValues>) {
    onChange({ values: { ...values, ...patch }, invalidMessage: null, error: null });
  }

  return (
    <li className="flex flex-col gap-2 rounded-md border p-2">
      <div className="flex items-start gap-2">
        <label className="flex min-h-11 min-w-0 flex-1 cursor-pointer items-start gap-3 py-1">
          <input
            type="checkbox"
            checked={row.selected}
            disabled={disabled || row.created}
            onChange={(event) => onChange({ selected: event.target.checked })}
            className="mt-1 size-4 shrink-0 accent-primary"
          />
          <span className="flex min-w-0 flex-col text-sm">
            <span className="font-medium break-words">{title}</span>
            <span className="text-muted-foreground">{values.scheduledDate ? formatDate(values.scheduledDate) : "Chưa có ngày"}</span>
            {values.supplies.length > 0 && (
              <span className="break-words text-muted-foreground">
                {values.supplies
                  .map((supply) => {
                    const label = row.supplyLabels[supply.supplyId];
                    return supply.plannedQuantity
                      ? `${label.name} ${supply.plannedQuantity} ${unitLabels[label.unit]}`
                      : `${label.name} (chưa có lượng)`;
                  })
                  .join(", ")}
              </span>
            )}
            {values.note && <span className="break-words text-muted-foreground">{values.note}</span>}
          </span>
        </label>
        {row.created ? (
          <Badge variant="secondary">Đã tạo</Badge>
        ) : (
          <Button
            type="button"
            variant="ghost"
            className="h-11"
            disabled={disabled}
            aria-expanded={row.editing}
            aria-label={row.editing ? `Thu gọn ${title}` : `Sửa ${title}`}
            onClick={() => onChange({ editing: !row.editing })}
          >
            {row.editing ? "Thu gọn" : "Sửa"}
          </Button>
        )}
      </div>

      {row.invalidMessage && <FieldError>{row.invalidMessage}</FieldError>}
      {row.error !== null && <ErrorAlert error={row.error} />}

      {row.editing && !row.created && (
        <fieldset disabled={disabled} className="border-t pt-3">
          <FieldGroup>
            <Field>
              <FieldLabel htmlFor={`${id}-type`}>Loại công việc</FieldLabel>
              <NativeSelect
                id={`${id}-type`}
                className="w-full"
                value={values.type}
                onChange={(event) => setValues({ type: event.target.value as FarmTaskType })}
              >
                {farmTaskTypes.map((type) => (
                  <NativeSelectOption key={type} value={type}>
                    {farmTaskTypeLabels[type]}
                  </NativeSelectOption>
                ))}
              </NativeSelect>
            </Field>
            {values.type === "Other" && (
              <Field>
                <FieldLabel htmlFor={`${id}-type-other`}>Tên loại công việc</FieldLabel>
                <Input
                  id={`${id}-type-other`}
                  value={values.typeOther}
                  onChange={(event) => setValues({ typeOther: event.target.value })}
                />
              </Field>
            )}
            <Field>
              <FieldLabel htmlFor={`${id}-date`}>Ngày dự kiến</FieldLabel>
              <Input
                id={`${id}-date`}
                type="date"
                value={values.scheduledDate}
                onChange={(event) => setValues({ scheduledDate: event.target.value })}
              />
            </Field>
            {values.supplies.map((supply) => {
              const label = row.supplyLabels[supply.supplyId];
              return (
                <Field key={supply.supplyId}>
                  <FieldLabel htmlFor={`${id}-${supply.supplyId}`}>
                    {label.name} ({unitLabels[label.unit]})
                  </FieldLabel>
                  <div className="flex gap-2">
                    <Input
                      id={`${id}-${supply.supplyId}`}
                      inputMode="decimal"
                      autoComplete="off"
                      placeholder="Lượng dự kiến"
                      value={supply.plannedQuantity}
                      onChange={(event) =>
                        setValues({
                          supplies: values.supplies.map((s) =>
                            s.supplyId === supply.supplyId ? { ...s, plannedQuantity: event.target.value } : s,
                          ),
                        })
                      }
                    />
                    <Button
                      type="button"
                      variant="ghost"
                      size="icon"
                      className="size-11 text-destructive hover:text-destructive"
                      aria-label={`Bỏ vật tư ${label.name}`}
                      onClick={() =>
                        setValues({ supplies: values.supplies.filter((s) => s.supplyId !== supply.supplyId) })
                      }
                    >
                      <Trash2Icon />
                    </Button>
                  </div>
                </Field>
              );
            })}
            <Field>
              <FieldLabel htmlFor={`${id}-note`}>Ghi chú</FieldLabel>
              <Textarea
                id={`${id}-note`}
                rows={2}
                value={values.note}
                onChange={(event) => setValues({ note: event.target.value })}
              />
            </Field>
          </FieldGroup>
        </fieldset>
      )}
    </li>
  );
}
