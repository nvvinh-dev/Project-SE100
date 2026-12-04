import { useNavigate, useSearchParams } from "react-router";
import { PageHeader } from "@/components/common/PageHeader";
import { showSuccess } from "@/components/common/toast";
import { SeasonForm, type SeasonFormSubmit } from "@/features/seasons/components/SeasonForm";
import { useCreateSeason } from "@/features/seasons/queries";
import {
  getEmptySeasonFormValues,
  setSeasonFieldErrors,
  toCreateSeasonRequest,
} from "@/features/seasons/schemas";
import { formatSeasonName } from "@/lib/format";

/** `/seasons/new`: tạo mùa vụ mới (Chủ hộ, FR-SEA-01); nhận `?plotId=` khi mở từ chi tiết thửa. */
export function SeasonCreatePage() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const initialPlotId = searchParams.get("plotId") ?? "";
  const createSeason = useCreateSeason();
  const backTo = initialPlotId ? `/plots/${initialPlotId}` : "/seasons";

  const handleSubmit: SeasonFormSubmit = async (values, setError) => {
    try {
      const season = await createSeason.mutateAsync(toCreateSeasonRequest(values));
      showSuccess(`Đã tạo mùa vụ ${formatSeasonName(season)}.`);
      void navigate(`/seasons/${season.id}`, { replace: true });
    } catch (error) {
      if (!setSeasonFieldErrors(error, setError)) {
        return { error };
      }
    }
  };

  return (
    <div className="flex flex-col gap-6">
      <PageHeader title="Thêm mùa vụ" backTo={backTo} />
      <SeasonForm
        mode="create"
        defaultValues={{ ...getEmptySeasonFormValues(), plotId: initialPlotId }}
        onSubmit={handleSubmit}
        pending={createSeason.isPending}
        backTo={backTo}
      />
    </div>
  );
}
