import { Loader2Icon, SparklesIcon } from "lucide-react";
import { DateText } from "@/components/common/DateText";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { PermissionGate } from "@/components/common/PermissionGate";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { getAIBlock } from "@/features/ai/ai-availability";
import { AIBlockedAlert } from "@/features/ai/components/AIBlockedAlert";
import { AIGeneratedLabel } from "@/features/ai/components/AIGeneratedLabel";
import { AIQuotaText } from "@/features/ai/components/AIQuotaText";
import { useAIQuota, useCreateSeasonSummary, useSeasonSummary } from "@/features/ai/queries";
import { ACCESS, canAccess } from "@/lib/auth/access";
import { useCurrentUser } from "@/lib/auth/use-current-user";

interface SeasonSummaryCardProps {
  seasonId: string;
}

/**
 * Khối "Tóm tắt bằng AI" ở tab Tổng quan của mùa vụ đã chốt (FR-AI-01). Trang chỉ đặt khối này khi mùa vụ `Closed`;
 * khối tự ẩn với người không phải Chủ hộ hoặc Thành viên hộ có quyền Quản lý tài chính.
 */
export function SeasonSummaryCard({ seasonId }: SeasonSummaryCardProps) {
  const currentUser = useCurrentUser();
  const allowed = currentUser.data !== undefined && canAccess(currentUser.data, ACCESS.financeManager);

  return (
    <PermissionGate allowed={allowed}>
      <SeasonSummaryContent seasonId={seasonId} />
    </PermissionGate>
  );
}

function SeasonSummaryContent({ seasonId }: SeasonSummaryCardProps) {
  const summary = useSeasonSummary(seasonId);
  const quota = useAIQuota();
  const create = useCreateSeasonSummary(seasonId);

  const block = getAIBlock(quota.data, create.error);
  const otherError = create.isError && block === null ? create.error : null;
  const current = summary.data ?? null;

  return (
    <section className="flex flex-col gap-3 rounded-lg border bg-card p-4">
      <h2 className="flex items-center gap-2 text-sm font-semibold">
        <SparklesIcon className="size-4" aria-hidden />
        Tóm tắt bằng AI
      </h2>

      {summary.isPending && (
        <div role="status" className="flex flex-col gap-2">
          <span className="sr-only">Đang tải</span>
          <Skeleton className="h-4 w-full" />
          <Skeleton className="h-4 w-2/3" />
        </div>
      )}

      {summary.isError && <ErrorAlert error={summary.error} onRetry={() => void summary.refetch()} />}

      {summary.isSuccess && current === null && (
        <p className="text-sm text-muted-foreground">
          Chưa có tóm tắt. AI viết đoạn ngắn về sản lượng so với mục tiêu, chi phí, doanh thu và so với mùa trước cùng thửa.
        </p>
      )}

      {current !== null && (
        <div className="flex flex-col gap-2">
          <AIGeneratedLabel />
          {current.createdBeforeLastClose && (
            <p className="rounded-md bg-amber-50 p-2 text-sm text-amber-900">
              Bản tóm tắt này tạo trước lần chốt gần nhất, số liệu có thể đã thay đổi. Nên tạo lại.
            </p>
          )}
          <p className="text-sm leading-relaxed whitespace-pre-line">{current.content}</p>
          <p className="text-xs text-muted-foreground">
            Tạo lúc <DateText value={current.createdAt} withTime />
          </p>
        </div>
      )}

      {block && <AIBlockedAlert block={block} onRetry={() => create.reset()} />}
      {otherError && <ErrorAlert error={otherError} />}

      {summary.isSuccess && (
        <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
          <AIQuotaText />
          <Button
            type="button"
            variant={current === null ? "default" : "outline"}
            className="h-11"
            disabled={block !== null || create.isPending}
            onClick={() => create.mutate()}
          >
            {create.isPending && <Loader2Icon data-icon="inline-start" className="animate-spin" />}
            {current === null ? "Tạo tóm tắt" : "Tạo lại"}
          </Button>
        </div>
      )}
    </section>
  );
}
