import { useNavigate, useSearchParams } from "react-router";
import { PageHeader } from "@/components/common/PageHeader";
import { showError, showSuccess } from "@/components/common/toast";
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

  const createMutation = useCreateFarmTask();

  const backTo = initialSeasonId ? `/seasons/${initialSeasonId}` : "/tasks";

  return (
    <div className="mx-auto flex w-full max-w-2xl flex-col gap-6">
      <PageHeader title="Thêm công việc" backTo={backTo} />

      <FarmTaskForm
        mode="create"
        defaultValues={getEmptyFarmTaskFormValues(initialSeasonId)}
        backTo={backTo}
        submitLabel="Tạo công việc"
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
  );
}
