import { useState } from "react";
import { Combobox, type ComboboxOption } from "@/components/common/Combobox";
import { CustomerQuickCreateDialog } from "@/features/sales/components/CustomerQuickCreateDialog";
import { useCustomer, useCustomers } from "@/features/sales/queries";

interface CustomerSelectProps {
  id: string;
  value: string;
  onChange: (customerId: string) => void;
  invalid?: boolean;
  /**
   * Form điều chỉnh: khách hàng đang gắn với giao dịch vẫn hiện trong ô dù đã ngừng sử dụng (BR-GEN-13 cho phép
   * giữ nguyên khách hàng cũ). Form tạo để trống.
   */
  keepCurrent?: string;
}

// Đủ cho danh mục khách hàng của một hộ; muốn tìm sâu hơn thì gõ để backend lọc.
const PAGE_SIZE = 100;

/**
 * Ô chọn khách hàng: một ô `Combobox`, gõ tên hoặc số điện thoại để tìm; chỉ liệt kê khách hàng đang sử dụng (BR-GEN-13).
 * Dòng "Thêm khách hàng" ở cuối danh sách mở hộp thoại tạo nhanh, tạo xong chọn sẵn khách đó.
 */
export function CustomerSelect({ id, value, onChange, invalid = false, keepCurrent }: CustomerSelectProps) {
  const [search, setSearch] = useState("");
  const [createOpen, setCreateOpen] = useState(false);
  const [createName, setCreateName] = useState("");
  const customers = useCustomers({ status: "Active", search: search.trim() || undefined, pageSize: PAGE_SIZE });
  // Khách đang chọn có thể nằm ngoài kết quả tìm, vừa tạo, hoặc đã ngừng sử dụng (form điều chỉnh).
  const current = useCustomer(value);
  const items = customers.data?.items ?? [];

  const options: ComboboxOption[] = [
    { value: "", label: "Không chọn" },
    ...items.map((customer) => ({
      value: customer.id,
      label: customer.name,
      code: customer.code,
      description: customer.phone ?? undefined,
    })),
  ];
  const currentLabel =
    current.data && (current.data.status === "Active" || value === keepCurrent)
      ? current.data.status === "Inactive"
        ? `${current.data.name} (ngừng sử dụng)`
        : current.data.name
      : undefined;

  return (
    <>
      <Combobox
        id={id}
        value={value}
        onChange={onChange}
        options={options}
        selectedLabel={currentLabel}
        selectedCode={current.data?.code}
        placeholder="Chọn khách hàng"
        searchPlaceholder="Tìm theo tên hoặc mã"
        emptyText="Chưa có khách hàng phù hợp."
        onSearchChange={setSearch}
        loading={customers.isPending}
        createAction={{
          label: "Thêm khách hàng",
          onSelect: () => {
            setCreateName(search.trim());
            setCreateOpen(true);
          },
        }}
        invalid={invalid}
      />
      <CustomerQuickCreateDialog
        open={createOpen}
        onOpenChange={setCreateOpen}
        initialName={createName}
        onCreated={(customer) => onChange(customer.id)}
      />
    </>
  );
}
