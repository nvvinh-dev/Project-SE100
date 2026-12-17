import { zodResolver } from "@hookform/resolvers/zod";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { Navigate, useNavigate, useParams } from "react-router";
import { NotFoundPage } from "@/app/pages/NotFoundPage";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { FormActionBar } from "@/components/common/FormActionBar";
import { ImagePicker } from "@/components/common/ImagePicker";
import { LoadingState } from "@/components/common/LoadingState";
import { PageHeader } from "@/components/common/PageHeader";
import { showSuccess } from "@/components/common/toast";
import { Field, FieldError, FieldLabel } from "@/components/ui/field";
import { Textarea } from "@/components/ui/textarea";
import { useFarmTask, useRejectFarmTask } from "@/features/farm-tasks/queries";
import { canRejectFarmTask } from "@/features/farm-tasks/rejection";
import { rejectFarmTaskSchema } from "@/features/farm-tasks/schemas";
import { formatFarmTaskTitle } from "@/features/farm-tasks/task-format";
import type { FarmTaskDetail } from "@/features/farm-tasks/types";
import { ApiError } from "@/lib/api-error";
import { useCurrentUser } from "@/lib/auth/use-current-user";
import { EVIDENCE_MAX_BYTES, MAX_EVIDENCE_PHOTOS } from "@/lib/image-files";

export function FarmTaskRejectPage() {
  const { id = "" } = useParams();
  const query = useFarmTask(id);
  const { data: user } = useCurrentUser();
  if (query.isPending || !user) return <LoadingState variant="form" />;
  if (query.isError) {
    return query.error instanceof ApiError && query.error.code === "NOT_FOUND"
      ? <NotFoundPage />
      : <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />;
  }
  if (!canRejectFarmTask(query.data, user)) return <Navigate replace to={`/tasks/${id}`} />;
  return <RejectForm key={query.data.currentAssignment?.id} task={query.data} worker={user.role === "Worker"} />;
}

function RejectForm({ task, worker }: { task: FarmTaskDetail; worker: boolean }) {
  const navigate = useNavigate();
  const reject = useRejectFarmTask(task.id);
  const [photos, setPhotos] = useState<File[]>([]);
  // Giữ phiên bản lúc mở form để không vô tình từ chối nội dung vừa bị sửa.
  const [version] = useState(task.version);
  const { register, handleSubmit, formState: { errors, isDirty } } = useForm({
    resolver: zodResolver(rejectFarmTaskSchema),
    defaultValues: { reason: "" },
  });
  const detail = `/tasks/${task.id}`;
  const error = reject.error instanceof ApiError ? reject.error : null;
  const photoError = error?.fieldErrors.photos?.[0] ?? (error?.code === "FILE_INVALID" ? error.message : undefined);
  const reasonError = errors.reason?.message ?? error?.fieldErrors.reason?.[0];

  return (
    <form
      className="mx-auto flex w-full max-w-2xl flex-col gap-5"
      onSubmit={handleSubmit(({ reason }) => {
        reject.mutate({ reason, version, photos }, {
          onSuccess: () => {
            showSuccess("Đã từ chối việc.");
            void navigate(worker ? "/tasks" : detail, { replace: true });
          },
        });
      })}
    >
      <PageHeader title="Từ chối việc" description={formatFarmTaskTitle(task)} />
      <div className="flex flex-col gap-5 rounded-xl border bg-card p-4">
        <p className="text-sm">Việc sẽ trở về chưa giao người, người giao và Chủ hộ được báo.</p>
        <Field data-invalid={!!reasonError}>
          <FieldLabel htmlFor="reason">Lý do từ chối <span className="text-destructive">*</span></FieldLabel>
          <Textarea
            id="reason"
            rows={4}
            aria-required
            aria-invalid={!!reasonError}
            disabled={reject.isPending}
            {...register("reason", { onChange: () => { if (reject.isError) reject.reset(); } })}
          />
          {reasonError && <FieldError>{reasonError}</FieldError>}
        </Field>
        <Field>
          <FieldLabel>Ảnh minh chứng</FieldLabel>
          <p className="text-sm text-muted-foreground">Không bắt buộc. Tối đa 5 ảnh JPEG, PNG hoặc WebP, mỗi ảnh tối đa 5 MB.</p>
          <ImagePicker
            value={photos}
            onChange={(files) => { setPhotos(files); reject.reset(); }}
            maxCount={MAX_EVIDENCE_PHOTOS}
            maxBytes={EVIDENCE_MAX_BYTES}
            sizeLabel="Mỗi ảnh minh chứng"
            error={photoError}
            disabled={reject.isPending}
          />
        </Field>
        {reject.isError && !photoError && !reasonError && (
          <ErrorAlert
            error={reject.error}
            retryLabel="Tải lại"
            onRetry={error?.code === "CONCURRENCY_CONFLICT" ? () => void navigate(detail, { replace: true }) : undefined}
          />
        )}
      </div>
      <FormActionBar backTo={detail} isDirty={isDirty || photos.length > 0} submitLabel="Gửi từ chối" pending={reject.isPending} />
    </form>
  );
}
