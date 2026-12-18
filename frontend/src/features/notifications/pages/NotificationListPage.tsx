import { CheckCheckIcon, CheckIcon, EllipsisIcon, Trash2Icon } from "lucide-react";
import { useState } from "react";
import { Navigate, useSearchParams } from "react-router";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { EmptyState } from "@/components/common/EmptyState";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { LoadingState } from "@/components/common/LoadingState";
import { PageHeader } from "@/components/common/PageHeader";
import { Pagination } from "@/components/common/Pagination";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from "@/components/ui/dropdown-menu";
import { NativeSelect, NativeSelectOption } from "@/components/ui/native-select";
import { NotificationRow } from "@/features/notifications/components/NotificationRow";
import { notificationParams, readNotificationQuery } from "@/features/notifications/notification-query";
import {
  useDeleteNotification,
  useMarkAllAsRead,
  useMarkAsRead,
  useNotifications,
  useOpenNotification,
} from "@/features/notifications/queries";
import type { NotificationListItem } from "@/features/notifications/types";
import { notificationTypeLabels } from "@/lib/enum-labels";
import { notificationTypes } from "@/lib/enums";

export function NotificationListPage() {
  const [params, setParams] = useSearchParams();
  const query = readNotificationQuery(params);
  const list = useNotifications(query);
  const markAll = useMarkAllAsRead();
  const markOne = useMarkAsRead();
  const remove = useDeleteNotification();
  const openItem = useOpenNotification();
  const [selected, setSelected] = useState<NotificationListItem | null>(null);
  const busy = markAll.isPending || markOne.isPending || remove.isPending || openItem.isPending;
  const filtered = query.type !== undefined || query.isRead !== undefined;
  const clear = <Button variant="outline" className="min-h-11" onClick={() => setParams({}, { flushSync: true })}>Bỏ lọc</Button>;

  // Cập nhật bộ lọc trước khi người dùng có thể bấm phân trang trên danh sách cũ.
  function changeFilter(filter: Partial<Pick<typeof query, "type" | "isRead">>) {
    setParams(notificationParams({ ...query, ...filter, page: 1 }), { flushSync: true });
  }

  // Sau khi xóa hoặc đánh dấu tin cuối của trang đang lọc, trang hiện tại có thể không còn.
  if (list.data && !list.isFetching && !list.isError) {
    const { totalCount, pageSize } = list.data.meta;
    const lastPage = Math.max(1, Math.ceil(totalCount / pageSize));
    if (query.page > lastPage) {
      return <Navigate replace to={{ search: notificationParams({ ...query, page: lastPage }).toString() }} />;
    }
  }

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <PageHeader title="Thông báo" />
        <Button variant="outline" className="min-h-11" disabled={busy} onClick={() => markAll.mutate()}>
          <CheckCheckIcon /> Đánh dấu tất cả đã đọc
        </Button>
      </div>

      <div className="flex flex-wrap items-center gap-2">
        <NativeSelect
          aria-label="Loại thông báo"
          className="w-full min-w-0 md:w-auto [&_select]:h-11"
          value={query.type ?? ""}
          onChange={(event) => {
            const type = notificationTypes.find((value) => value === event.target.value);
            changeFilter({ type });
          }}
        >
          <NativeSelectOption value="">Tất cả loại thông báo</NativeSelectOption>
          {notificationTypes.map((type) => (
            <NativeSelectOption key={type} value={type}>{notificationTypeLabels[type]}</NativeSelectOption>
          ))}
        </NativeSelect>
        <NativeSelect
          aria-label="Trạng thái đọc"
          className="min-w-0 flex-1 md:flex-none [&_select]:h-11"
          value={query.isRead?.toString() ?? ""}
          onChange={(event) => {
            const value = event.target.value;
            changeFilter({ isRead: value ? value === "true" : undefined });
          }}
        >
          <NativeSelectOption value="">Tất cả</NativeSelectOption>
          <NativeSelectOption value="false">Chưa đọc</NativeSelectOption>
          <NativeSelectOption value="true">Đã đọc</NativeSelectOption>
        </NativeSelect>
        {filtered && !!list.data?.items.length && clear}
      </div>

      {list.isPending ? (
        <LoadingState />
      ) : list.isError ? (
        <ErrorAlert error={list.error} onRetry={() => void list.refetch()} />
      ) : list.data.items.length === 0 ? (
        <EmptyState
          message={filtered ? "Không có kết quả phù hợp." : "Chưa có thông báo nào."}
          action={filtered ? clear : undefined}
        />
      ) : (
        <>
          <ul className="grid gap-2 md:gap-0 md:divide-y md:overflow-hidden md:rounded-xl md:border">
            {list.data.items.map((item) => (
              <li key={item.id} className="flex items-center overflow-hidden rounded-xl border bg-card md:rounded-none md:border-0 md:even:bg-muted/40">
                <div className="min-w-0 flex-1">
                  <NotificationRow item={item} now={list.dataUpdatedAt} disabled={busy} onOpen={openItem.mutate} />
                </div>
                <DropdownMenu>
                  <DropdownMenuTrigger asChild>
                    <Button variant="ghost" className="mr-1 size-11" aria-label={`Thao tác với thông báo: ${item.message}`} disabled={busy}>
                      <EllipsisIcon />
                    </Button>
                  </DropdownMenuTrigger>
                  <DropdownMenuContent align="end">
                    <DropdownMenuItem className="min-h-11" disabled={!!item.readAt} onSelect={() => markOne.mutate(item.id)}>
                      <CheckIcon /> Đánh dấu đã đọc
                    </DropdownMenuItem>
                    <DropdownMenuItem className="min-h-11" variant="destructive" onSelect={() => setSelected(item)}>
                      <Trash2Icon /> Xóa thông báo
                    </DropdownMenuItem>
                  </DropdownMenuContent>
                </DropdownMenu>
              </li>
            ))}
          </ul>
          <Pagination meta={list.data.meta} onPageChange={(page) => setParams(notificationParams({ ...query, page }))} />
        </>
      )}
      <ConfirmDialog
        open={selected !== null}
        onOpenChange={(open) => { if (!open) setSelected(null); }}
        title="Xóa thông báo?"
        description="Thông báo này sẽ bị xóa vĩnh viễn khỏi danh sách của bạn."
        confirmLabel="Xóa thông báo"
        destructive
        pending={remove.isPending}
        onConfirm={() => {
          if (selected) remove.mutate(selected.id, { onSuccess: () => setSelected(null) });
        }}
      />
    </div>
  );
}
