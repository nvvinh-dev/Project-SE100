import { PlusIcon } from "lucide-react";
import { useMemo } from "react";
import { Link, useNavigate } from "react-router";
import { Combobox, type ComboboxOption } from "@/components/common/Combobox";
import { buttonVariants } from "@/components/ui/button";
import { useActiveCrops } from "@/features/seasons/queries";
import type { CropOptionItem } from "@/features/seasons/types";
import { unitLabels } from "@/lib/enum-labels";

interface CropSelectProps {
  id: string;
  value: string;
  onChange: (cropId: string, crop?: CropOptionItem) => void;
  disabled?: boolean;
  invalid?: boolean;
  selectedCropFallback?: { id: string; code: string; name: string; yieldUnit: string };
}

/** Ô chọn cây trồng dùng Combobox (FR-SEA-01, FR-SEA-02): chỉ chọn cây Active, có lối tạo mới khi rỗng. */
export function CropSelect({
  id,
  value,
  onChange,
  disabled = false,
  invalid = false,
  selectedCropFallback,
}: CropSelectProps) {
  const navigate = useNavigate();
  const cropsQuery = useActiveCrops();
  const allCrops = useMemo(() => cropsQuery.data ?? [], [cropsQuery.data]);

  const options = useMemo<ComboboxOption[]>(
    () =>
      allCrops.map((crop) => ({
        value: crop.id,
        label: `${crop.name} (${unitLabels[crop.yieldUnit] ?? crop.yieldUnit})`,
        code: crop.code,
      })),
    [allCrops],
  );

  const selectedLabel =
    selectedCropFallback && selectedCropFallback.id === value ? selectedCropFallback.name : undefined;
  const isEmpty = !cropsQuery.isPending && allCrops.length === 0 && !selectedLabel;

  function handleChange(cropId: string) {
    const found = allCrops.find((c) => c.id === cropId);
    onChange(cropId, found);
  }

  return (
    <div className="flex flex-col gap-2">
      <Combobox
        id={id}
        value={value}
        onChange={handleChange}
        options={options}
        selectedLabel={selectedLabel}
        selectedCode={selectedLabel ? selectedCropFallback?.code : undefined}
        placeholder="Chọn cây trồng"
        searchPlaceholder="Tìm theo tên hoặc mã"
        emptyText={isEmpty ? "Chưa có cây trồng nào." : "Không tìm thấy cây trồng phù hợp."}
        loading={cropsQuery.isPending}
        createAction={{
          label: "Thêm cây trồng",
          onSelect: () => void navigate("/crops/new"),
        }}
        disabled={disabled}
        invalid={invalid}
      />
      {isEmpty && (
        <div className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-dashed p-2.5 text-sm">
          <span className="text-muted-foreground">Chưa có cây trồng nào.</span>
          <Link to="/crops/new" className={buttonVariants({ variant: "outline", size: "sm", className: "min-h-9" })}>
            <PlusIcon data-icon="inline-start" />
            Thêm cây trồng
          </Link>
        </div>
      )}
    </div>
  );
}
