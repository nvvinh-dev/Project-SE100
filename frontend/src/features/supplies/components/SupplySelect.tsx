import { useState } from "react";
import { useNavigate } from "react-router";
import { Combobox, type ComboboxOption } from "@/components/common/Combobox";
import { useSupplies, useSupply } from "@/features/supplies/queries";
import { ACCESS, canAccess } from "@/lib/auth/access";
import { useCurrentUser } from "@/lib/auth/use-current-user";
import { unitLabels } from "@/lib/enum-labels";
import type { RecordStatus } from "@/lib/enums";

interface SupplySelectProps {
  id: string;
  value: string;
  onChange: (supplyId: string) => void;
  /** Chỉ liệt kê vật tư ở trạng thái này: nhập kho chỉ `Active`; điều chỉnh để trống vì vật tư ngừng dùng vẫn điều chỉnh được. */
  status?: RecordStatus;
  invalid?: boolean;
  /** Dùng làm bộ lọc: dòng trống chọn được, mang nhãn này (ví dụ "Tất cả vật tư"). Form nhập liệu để trống. */
  emptyLabel?: string;
}

// Mỗi lần chỉ tải một trang; danh sách dài thì người dùng gõ để backend lọc.
const PAGE_SIZE = 100;

/** Ô chọn vật tư: một ô `Combobox`, gõ ngay trong danh sách để tìm theo mã, tên (mẫu trang form). */
export function SupplySelect({ id, value, onChange, status, invalid = false, emptyLabel }: SupplySelectProps) {
  const navigate = useNavigate();
  const { data: user } = useCurrentUser();
  const [search, setSearch] = useState("");
  const supplies = useSupplies({ search: search.trim() || undefined, status, page: 1, pageSize: PAGE_SIZE });
  const selected = useSupply(value);
  const items = supplies.data?.items ?? [];
  // Kho chưa có vật tư nào (không phải do đang tìm): Chủ hộ có lối tạo vật tư ngay từ ô chọn.
  const storeIsEmpty = supplies.isSuccess && items.length === 0 && search.trim() === "";
  // Form nhập, xuất chỉ lấy vật tư đang sử dụng: hộ có vật tư nhưng đều ngừng sử dụng cũng rơi vào đây.
  const emptyStoreText = status === "Active" ? "Chưa có vật tư đang sử dụng." : "Chưa có vật tư nào.";
  const canCreate = emptyLabel === undefined && user !== undefined && canAccess(user, ACCESS.owner);

  const options: ComboboxOption[] = items.map((supply) => ({
    value: supply.id,
    label: supply.name,
    code: supply.code,
    description: unitLabels[supply.unit],
  }));
  if (emptyLabel !== undefined) {
    options.unshift({ value: "", label: emptyLabel });
  }

  return (
    <Combobox
      id={id}
      value={value}
      onChange={onChange}
      options={options}
      // Vật tư đang chọn có thể không nằm trong kết quả tìm, vẫn phải hiện tên trong ô.
      selectedLabel={selected.data ? selected.data.name : undefined}
      selectedCode={selected.data?.code}
      placeholder={emptyLabel ?? "Chọn vật tư"}
      searchPlaceholder="Gõ mã hoặc tên vật tư"
      emptyText={storeIsEmpty ? emptyStoreText : "Không có vật tư phù hợp."}
      onSearchChange={setSearch}
      loading={supplies.isPending}
      createAction={
        storeIsEmpty && canCreate ? { label: "Thêm vật tư", onSelect: () => void navigate("/supplies/new") } : undefined
      }
      invalid={invalid}
    />
  );
}
