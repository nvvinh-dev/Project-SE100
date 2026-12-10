import { Loader2Icon, SparklesIcon } from "lucide-react";
import { type FormEvent, useState } from "react";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { getAIBlock } from "@/features/ai/ai-availability";
import { AIBlockedAlert } from "@/features/ai/components/AIBlockedAlert";
import { AIGeneratedLabel } from "@/features/ai/components/AIGeneratedLabel";
import { AIQuotaText } from "@/features/ai/components/AIQuotaText";
import { useAIQuota, useCreateTaskEntryDraft } from "@/features/ai/queries";
import { TASK_ENTRY_TEXT_MAX_LENGTH, type TaskEntryDraftResponse } from "@/features/ai/types";

export interface TaskEntryDraftApplyResult {
  /** Bản nháp có vật tư nhưng form đang ẩn khối vật tư nên chưa điền được. */
  suppliesSkipped: boolean;
}

interface TaskEntryDraftCardProps {
  farmTaskId: string;
  /**
   * Điền bản nháp vào các ô của form ghi kết quả. Chỉ điền, không lưu: người dùng xem, sửa rồi mới bấm "Lưu kết quả"
   * (BR-AI-03). Ô nào bản nháp để `null` thì giữ nguyên giá trị đang có.
   */
  onApply: (draft: TaskEntryDraftResponse) => TaskEntryDraftApplyResult;
}

/**
 * Khối "Nhập bằng câu" ở `/tasks/:id/result` (FR-AI-03): gõ câu mô tả việc đã làm, AI tách thành bản nháp rồi điền vào form.
 * Trang chỉ đặt khối này cho Chủ hộ, Thành viên hộ; bản cho Nhân công không có.
 */
export function TaskEntryDraftCard({ farmTaskId, onApply }: TaskEntryDraftCardProps) {
  const quota = useAIQuota();
  const create = useCreateTaskEntryDraft();
  const [text, setText] = useState("");
  const [applied, setApplied] = useState<TaskEntryDraftResponse | null>(null);
  const [suppliesSkipped, setSuppliesSkipped] = useState(false);

  const block = getAIBlock(quota.data, create.error);
  const otherError = create.isError && block === null ? create.error : null;
  const unmatched = applied?.supplies.filter((s) => s.supplyId === null) ?? [];

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    // Khối nằm cạnh form ghi kết quả: chặn sự kiện để không gửi form đó.
    event.preventDefault();
    event.stopPropagation();
    const trimmed = text.trim();
    if (!trimmed || block !== null || create.isPending) {
      return;
    }

    create.mutate(
      { farmTaskId, text: trimmed },
      {
        onSuccess: (draft) => {
          setSuppliesSkipped(onApply(draft).suppliesSkipped);
          setApplied(draft);
        },
      },
    );
  }

  return (
    <section className="flex flex-col gap-3 rounded-lg border bg-card p-3">
      <h2 className="flex items-center gap-2 text-sm font-semibold">
        <SparklesIcon className="size-4" aria-hidden />
        Nhập bằng câu
      </h2>

      <form className="flex flex-col gap-2" onSubmit={handleSubmit}>
        <Textarea
          value={text}
          onChange={(event) => setText(event.target.value)}
          placeholder="hôm nay bón 5kg NPK cho thửa A, mất 1 tiếng rưỡi"
          aria-label="Câu mô tả việc đã làm"
          maxLength={TASK_ENTRY_TEXT_MAX_LENGTH}
          rows={2}
          disabled={block !== null}
        />
        {block && <AIBlockedAlert block={block} onRetry={() => create.reset()} />}
        {otherError && <ErrorAlert error={otherError} />}
        <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
          <AIQuotaText />
          <Button
            type="submit"
            variant="outline"
            className="h-11"
            disabled={block !== null || create.isPending || !text.trim()}
          >
            {create.isPending && <Loader2Icon data-icon="inline-start" className="animate-spin" />}
            Điền vào form
          </Button>
        </div>
      </form>

      {applied && (
        <div className="flex flex-col gap-2 border-t pt-3">
          <AIGeneratedLabel />
          <p className="text-sm">Đã điền bản nháp vào các ô bên dưới. Kiểm tra, sửa rồi bấm "Lưu kết quả"; chưa có gì được lưu.</p>
          {suppliesSkipped && (
            <p className="text-sm text-amber-900">
              Vật tư trong câu chưa được điền vì trạng thái đang chọn không phải "Hoàn thành công việc".
            </p>
          )}
          {!suppliesSkipped && unmatched.length > 0 && (
            <p className="text-sm text-amber-900">
              Chưa khớp được vật tư: {unmatched.map((s) => s.readName).join(", ")}. Chọn vật tư ở dòng còn trống.
            </p>
          )}
        </div>
      )}
    </section>
  );
}
