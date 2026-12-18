import { ImageOffIcon } from "lucide-react";
import { DateText } from "@/components/common/DateText";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { LoadingState } from "@/components/common/LoadingState";
import { ProtectedImage } from "@/components/common/ProtectedImage";
import { StatusBadge } from "@/components/common/StatusBadge";
import { Dialog, DialogContent, DialogTitle, DialogTrigger } from "@/components/ui/dialog";
import { useFarmTaskAssignments } from "@/features/farm-tasks/queries";
import type { FarmTaskAssignmentListItem } from "@/features/farm-tasks/types";
import { ApiError } from "@/lib/api-error";

export function FarmTaskAssignmentHistory({ taskId }: { taskId: string }) {
  const history = useFarmTaskAssignments(taskId);
  if (history.isPending) return <LoadingState rows={1} />;
  if (history.isError) {
    if (history.error instanceof ApiError && history.error.code === "NOT_FOUND") return null;
    return <ErrorAlert error={history.error} onRetry={() => void history.refetch()} />;
  }
  if (history.data.length === 0) return null;

  return (
    <section className="rounded-lg border px-4">
      <h2 className="pt-4 text-sm font-semibold">Lịch sử giao việc</h2>
      <ol className="divide-y">
        {history.data.map((item) => <Assignment key={item.id} item={item} />)}
      </ol>
    </section>
  );
}

function Assignment({ item }: { item: FarmTaskAssignmentListItem }) {
  return (
    <li className="flex flex-col gap-2 py-4 text-sm">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <p className="min-w-0 flex-1 basis-44 wrap-anywhere">
          <strong className="font-medium">{item.assignedByName}</strong> giao cho{" "}
          <strong className="font-medium">{item.assigneeName}</strong>
        </p>
        <StatusBadge kind="FarmTaskAssignmentStatus" value={item.status} />
      </div>
      <div className="flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground">
        <span>Giao lúc <DateText value={item.createdAt} withTime /></span>
        {item.acceptedAt && <span>Nhận lúc <DateText value={item.acceptedAt} withTime /></span>}
        {item.rejectedAt && <span>Từ chối lúc <DateText value={item.rejectedAt} withTime /></span>}
        {item.closedAt && <span>Kết thúc lúc <DateText value={item.closedAt} withTime /></span>}
      </div>
      {item.rejectReason && (
        <p className="whitespace-pre-wrap wrap-anywhere">
          <span className="font-medium">Lý do từ chối</span> · {item.rejectReason}
        </p>
      )}
      {item.photoIds.length > 0 && (
        <div className="flex flex-col gap-2">
          <p className="text-xs text-muted-foreground">Ảnh minh chứng ({item.photoIds.length})</p>
          <div className="flex flex-wrap gap-2">
            {item.photoIds.map((id, index) => (
              <EvidencePhoto key={id} id={id} number={index + 1} />
            ))}
          </div>
        </div>
      )}
    </li>
  );
}

function EvidencePhoto({ id, number }: { id: string; number: number }) {
  const src = `/farm-task-assignment-photos/${id}/content`;
  const label = `Ảnh minh chứng ${number}`;
  return (
    <Dialog>
      <DialogTrigger asChild>
        <button
          type="button"
          className="grid size-20 place-items-center overflow-hidden rounded-lg border bg-muted text-xs text-muted-foreground"
          aria-label={`Xem ảnh minh chứng ${number}`}
        >
          <ProtectedImage src={src} alt={label} verifyAccess className="size-full" fallback={<ImageOffIcon />} />
        </button>
      </DialogTrigger>
      <DialogContent aria-describedby={undefined} className="sm:max-w-3xl">
        <DialogTitle>{label}</DialogTitle>
        <ProtectedImage
          src={src}
          version="preview"
          alt={label}
          verifyAccess
          className="max-h-[75dvh] w-full object-contain"
          fallback={<p role="alert">Không thể xem ảnh minh chứng này.</p>}
        />
      </DialogContent>
    </Dialog>
  );
}
