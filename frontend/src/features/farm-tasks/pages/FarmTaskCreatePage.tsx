import { useState } from "react";
import { useNavigate, useSearchParams } from "react-router";
import { PageHeader } from "@/components/common/PageHeader";
import { showError, showSuccess } from "@/components/common/toast";
import { TaskPlanDraftCard } from "@/features/ai/components/TaskPlanDraftCard";
import { FarmTaskForm } from "@/features/farm-tasks/components/FarmTaskForm";
import { useCreateFarmTask } from "@/features/farm-tasks/queries";
import {
  applyFarmTaskFormServerErrors,
  getEmptyFarmTaskFormValues,
  toCreateFarmTaskRequest,
} from "@/features/farm-tasks/schemas";

export function FarmTaskCreatePage() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const initialSeasonId = searchParams.get("seasonId") ?? "";

  const [seasonId, setSeasonId] = useState(initialSeasonId);
  const [reviewingDrafts, setReviewingDrafts] = useState(false);

  const createMutation = useCreateFarmTask();

  const backTo = initialSeasonId ? `/seasons/${initialSeasonId}` : "/tasks";

  return (
    <div className="mx-auto flex w-full max-w-2xl flex-col gap-6">
      <PageHeader title="Thêm công việc" backTo={backTo} />

      {/* Đổi mùa vụ thì bỏ yêu cầu gợi ý của mùa vụ cũ. */}
      <TaskPlanDraftCard key={seasonId} seasonId={seasonId} backTo={backTo} onReviewingChange={setReviewingDrafts} />

      {/* Ẩn form (giữ dữ liệu đã nhập) khi đang xem gợi ý, để không có hai nút tạo cùng lúc. */}
      <div className={reviewingDrafts ? "hidden" : undefined}>
        <FarmTaskForm
          mode="create"
          defaultValues={getEmptyFarmTaskFormValues(initialSeasonId)}
          backTo={backTo}
          submitLabel="Tạo công việc"
          onSeasonChange={setSeasonId}
          pending={createMutation.isPending}
          onSubmit={async (values, setError) => {
            try {
              const created = await createMutation.mutateAsync(toCreateFarmTaskRequest(values));
              if (Array.isArray(created)) {
                showSuccess(`Đã tạo ${created.length} công việc`);
                void navigate(initialSeasonId ? `/tasks?seasonId=${initialSeasonId}` : "/tasks");
                return;
              }

              showSuccess("Đã tạo công việc mới.");
              void navigate(initialSeasonId ? `/seasons/${initialSeasonId}` : `/tasks/${created.id}`);
            } catch (error) {
              if (applyFarmTaskFormServerErrors(error, setError)) {
                return;
              }
              showError(error);
              return { error };
            }
          }}
        />
      </div>
    </div>
  );
}
