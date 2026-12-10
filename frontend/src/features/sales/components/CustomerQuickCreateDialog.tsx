import { zodResolver } from "@hookform/resolvers/zod";
import { Loader2Icon } from "lucide-react";
import { useState } from "react";
import { Controller, useForm } from "react-hook-form";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { showSuccess } from "@/components/common/toast";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Field, FieldError, FieldGroup, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { RequiredMark } from "@/features/sales/components/RequiredMark";
import { useCreateCustomer } from "@/features/sales/queries";
import {
  type CustomerFormOutput,
  customerFormSchema,
  type CustomerFormValues,
  emptyCustomerFormValues,
  setCustomerFieldErrors,
  toCreateCustomerRequest,
} from "@/features/sales/schemas";
import type { CustomerResponse } from "@/features/sales/types";

interface CustomerQuickCreateDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Gõ dở trong ô tìm thì điền sẵn làm tên. */
  initialName?: string;
  onCreated: (customer: CustomerResponse) => void;
}

/**
 * Hộp thoại "Thêm khách hàng" mở từ ô chọn khách của form bán (FR-SAL-08): chỉ tên, số điện thoại; các trường khác sửa sau
 * ở danh mục khách hàng. Tạo xong thì form bán chọn sẵn khách này và giữ nguyên dữ liệu đang nhập.
 */
export function CustomerQuickCreateDialog({ open, onOpenChange, initialName = "", onCreated }: CustomerQuickCreateDialogProps) {
  const createCustomer = useCreateCustomer();
  return (
    <Dialog open={open} onOpenChange={(next) => !createCustomer.isPending && onOpenChange(next)}>
      <DialogContent showCloseButton={false}>
        {/* Dựng lại mỗi lần mở để không còn lỗi, dữ liệu của lần trước. */}
        {open && (
          <QuickCreateForm
            initialName={initialName}
            mutation={createCustomer}
            onDone={() => onOpenChange(false)}
            onCreated={onCreated}
          />
        )}
      </DialogContent>
    </Dialog>
  );
}

function QuickCreateForm({
  initialName,
  mutation,
  onDone,
  onCreated,
}: {
  initialName: string;
  mutation: ReturnType<typeof useCreateCustomer>;
  onDone: () => void;
  onCreated: (customer: CustomerResponse) => void;
}) {
  const [submitError, setSubmitError] = useState<unknown>(null);
  const form = useForm<CustomerFormValues, unknown, CustomerFormOutput>({
    resolver: zodResolver(customerFormSchema),
    defaultValues: { ...emptyCustomerFormValues, name: initialName },
  });

  async function submit(values: CustomerFormOutput) {
    setSubmitError(null);
    try {
      const customer = await mutation.mutateAsync(toCreateCustomerRequest(values));
      showSuccess(`Đã thêm khách hàng ${customer.name}.`);
      onCreated(customer);
      onDone();
    } catch (error) {
      if (!setCustomerFieldErrors(error, form.setError)) {
        setSubmitError(error);
      }
    }
  }

  return (
    <form
      noValidate
      // Hộp thoại nằm trong form bán trên cây React: chặn sự kiện gửi lan lên để không gửi luôn form bán.
      onSubmit={(event) => {
        event.stopPropagation();
        void form.handleSubmit(submit)(event);
      }}
      className="grid gap-4"
    >
      <DialogHeader>
        <DialogTitle>Thêm khách hàng</DialogTitle>
        <DialogDescription>Ghi chú và các thông tin khác sửa sau ở danh mục khách hàng.</DialogDescription>
      </DialogHeader>
      <FieldGroup>
        <Controller
          name="name"
          control={form.control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor="quick-customer-name">
                Tên khách hàng
                <RequiredMark />
              </FieldLabel>
              <Input {...field} id="quick-customer-name" autoComplete="off" aria-invalid={fieldState.invalid} />
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />
        <Controller
          name="phone"
          control={form.control}
          render={({ field, fieldState }) => (
            <Field data-invalid={fieldState.invalid}>
              <FieldLabel htmlFor="quick-customer-phone">Số điện thoại</FieldLabel>
              <Input
                {...field}
                id="quick-customer-phone"
                type="tel"
                inputMode="tel"
                autoComplete="off"
                aria-invalid={fieldState.invalid}
              />
              <FieldError errors={[fieldState.error]} />
            </Field>
          )}
        />
      </FieldGroup>
      {submitError !== null && <ErrorAlert error={submitError} />}
      <DialogFooter>
        <Button type="button" variant="outline" onClick={onDone} disabled={mutation.isPending}>
          Quay lại
        </Button>
        <Button type="submit" disabled={mutation.isPending}>
          {mutation.isPending && <Loader2Icon data-icon="inline-start" className="animate-spin" />}
          Thêm khách hàng
        </Button>
      </DialogFooter>
    </form>
  );
}
