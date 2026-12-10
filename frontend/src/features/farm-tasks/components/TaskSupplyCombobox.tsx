import { useMemo, useState } from "react";
import { Combobox, type ComboboxGroup, type ComboboxOption } from "@/components/common/Combobox";
import { useSeasonSupplyPlans } from "@/features/seasons/queries";
import { useSupplies, useSupply } from "@/features/supplies/queries";
import { unitLabels } from "@/lib/enum-labels";
import { formatQuantity } from "@/lib/format";

interface TaskSupplyComboboxProps {
  id: string;
  seasonId: string;
  value: string;
  onChange: (supplyId: string) => void;
  invalid?: boolean;
}

const PAGE_SIZE = 100;

/**
 * Ô chọn vật tư khi tạo/sửa công việc (H9):
 * Đưa nhóm "Trong kế hoạch mùa vụ" (FR-SEA-04) lên đầu kèm lượng dự kiến, tiếp theo là các vật tư khác.
 */
export function TaskSupplyCombobox({ id, seasonId, value, onChange, invalid = false }: TaskSupplyComboboxProps) {
  const [search, setSearch] = useState("");
  const plansQuery = useSeasonSupplyPlans(seasonId);
  const suppliesQuery = useSupplies({
    search: search.trim() || undefined,
    status: "Active",
    page: 1,
    pageSize: PAGE_SIZE,
  });
  const selectedQuery = useSupply(value);

  const plans = useMemo(() => plansQuery.data ?? [], [plansQuery.data]);
  const supplies = useMemo(() => suppliesQuery.data?.items ?? [], [suppliesQuery.data?.items]);

  const options = useMemo<ComboboxOption[] | ComboboxGroup[]>(() => {
    const term = search.trim().toLowerCase();
    const plannedById = new Map(plans.map((p) => [p.supplyId, p]));

    const plannedOptions: ComboboxOption[] = plans
      .filter((p) => !term || p.supplyName.toLowerCase().includes(term))
      .map((p) => ({
        value: p.supplyId,
        label: `${p.supplyName} (${unitLabels[p.unit]})`,
        description: `Dự kiến mùa vụ: ${formatQuantity(p.plannedQuantity, p.unit)}`,
      }));

    const otherOptions: ComboboxOption[] = supplies
      .filter((s) => !plannedById.has(s.id))
      .map((s) => ({
        value: s.id,
        label: `${s.name} (${unitLabels[s.unit]})`,
        description: s.code,
      }));

    if (plannedOptions.length === 0) {
      return otherOptions;
    }

    const groups: ComboboxGroup[] = [{ heading: "Trong kế hoạch mùa vụ", options: plannedOptions }];
    if (otherOptions.length > 0) {
      groups.push({ heading: "Vật tư khác", options: otherOptions });
    }
    return groups;
  }, [plans, supplies, search]);

  const selectedLabel = selectedQuery.data
    ? `${selectedQuery.data.name} (${unitLabels[selectedQuery.data.unit]})`
    : undefined;

  return (
    <Combobox
      id={id}
      value={value}
      onChange={onChange}
      options={options}
      selectedLabel={selectedLabel}
      placeholder="Chọn vật tư"
      searchPlaceholder="Tìm theo mã, tên vật tư..."
      emptyText="Không tìm thấy vật tư phù hợp."
      onSearchChange={setSearch}
      loading={suppliesQuery.isPending}
      invalid={invalid}
    />
  );
}
