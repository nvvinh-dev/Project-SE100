import { useQuery } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { Link, useNavigate } from "react-router";
import { Combobox, type ComboboxOption } from "@/components/common/Combobox";
import { getPlot } from "@/features/plots/api";
import { plotKeys, usePlots } from "@/features/plots/queries";
import { formatPlotName } from "@/lib/format";

interface PlotSelectProps {
  id: string;
  value: string;
  onChange: (plotId: string) => void;
  disabled?: boolean;
  invalid?: boolean;
}

const PAGE_SIZE = 100;

/** Ô chọn thửa đất dùng Combobox (FR-SEA-01, FR-SEA-02): chỉ chọn thửa Active, có lối tạo mới khi rỗng. */
export function PlotSelect({ id, value, onChange, disabled = false, invalid = false }: PlotSelectProps) {
  const navigate = useNavigate();
  const [search, setSearch] = useState("");
  const plots = usePlots({ search: search.trim() || undefined, status: "Active", page: 1, pageSize: PAGE_SIZE });
  const selected = useQuery({
    queryKey: plotKeys.detail(value),
    queryFn: () => getPlot(value),
    enabled: Boolean(value),
  });

  const items = useMemo(() => plots.data?.items ?? [], [plots.data?.items]);
  const options = useMemo<ComboboxOption[]>(
    () =>
      items.map((plot) => ({
        value: plot.id,
        label: formatPlotName(plot.code, plot.locationDescription),
      })),
    [items],
  );

  const selectedLabel = selected.data
    ? formatPlotName(selected.data.code, selected.data.locationDescription)
    : undefined;
  const isEmpty = !plots.isPending && items.length === 0 && !search.trim();

  return (
    <div className="flex flex-col gap-2">
      <Combobox
        id={id}
        value={value}
        onChange={onChange}
        options={options}
        selectedLabel={selectedLabel}
        placeholder="Chọn thửa đất"
        searchPlaceholder="Tìm thửa đất theo mã, vị trí..."
        emptyText={isEmpty ? "Chưa có thửa đất đang sử dụng." : "Không tìm thấy thửa đất phù hợp."}
        onSearchChange={setSearch}
        loading={plots.isPending}
        createAction={{
          label: "Thêm thửa đất",
          onSelect: () => void navigate("/plots/new"),
        }}
        disabled={disabled}
        invalid={invalid}
      />
      {isEmpty && (
        <p className="text-sm text-muted-foreground">
          Chưa có thửa đất đang sử dụng.{" "}
          <Link to="/plots/new" className="text-primary underline hover:text-primary/80">
            Thêm thửa đất
          </Link>
        </p>
      )}
    </div>
  );
}
