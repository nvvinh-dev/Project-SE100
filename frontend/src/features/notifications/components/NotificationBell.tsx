import { BellIcon, CheckCheckIcon } from "lucide-react";
import { useState, useSyncExternalStore } from "react";
import { Link } from "react-router";
import { useFormNavigation } from "@/app/layouts/page-context";
import { illustrations } from "@/assets/illustrations";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { LoadingState } from "@/components/common/LoadingState";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogTitle, DialogTrigger } from "@/components/ui/dialog";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { NotificationRow } from "@/features/notifications/components/NotificationRow";
import { useMarkAllAsRead, useNotificationSummary, useOpenNotification } from "@/features/notifications/queries";

const desktop = "(min-width: 768px)";

function subscribeDesktop(onChange: () => void) {
  const media = window.matchMedia(desktop);
  media.addEventListener("change", onChange);
  return () => media.removeEventListener("change", onChange);
}

export function NotificationBell() {
  const [open, setOpen] = useState(false);
  const { onLinkClick } = useFormNavigation();
  const isDesktop = useSyncExternalStore(subscribeDesktop, () => window.matchMedia(desktop).matches);
  const summary = useNotificationSummary();
  const markAll = useMarkAllAsRead();
  const openItem = useOpenNotification(() => setOpen(false));
  const count = summary.data?.unreadCount ?? 0;
  const busy = markAll.isPending || openItem.isPending;
  const trigger = (
    <Button
      type="button"
      variant="ghost"
      className="relative size-11 shrink-0 rounded-full"
      aria-label={count ? `Thông báo, ${count} chưa đọc` : "Thông báo"}
    >
      <BellIcon className="size-5" />
      {count > 0 && (
        <span className="absolute top-0 right-0 min-w-4 rounded-full bg-destructive px-1 text-center text-[11px] leading-4 font-semibold text-white">
          {count > 99 ? "99+" : count}
        </span>
      )}
    </Button>
  );

  const content = (
    <>
      <div className="shrink-0 border-b px-4 pt-4 pb-2">
        {isDesktop ? <h2 className="text-lg font-semibold">Thông báo</h2> : <DialogTitle>Thông báo</DialogTitle>}
        <Button variant="link" className="min-h-11 px-0" disabled={!count || busy} onClick={() => markAll.mutate()}>
          <CheckCheckIcon /> Đánh dấu tất cả đã đọc
        </Button>
      </div>
      <div className="min-h-0 overflow-y-auto overscroll-contain">
        {summary.isPending ? (
          <LoadingState rows={3} />
        ) : summary.isError ? (
          <ErrorAlert error={summary.error} onRetry={() => void summary.refetch()} />
        ) : summary.data.recent.length === 0 ? (
          <div className="flex flex-col items-center gap-2 py-6 text-muted-foreground">
            <img src={illustrations.empty} alt="" className="h-20" />
            Chưa có thông báo nào.
          </div>
        ) : (
          <ul className="divide-y">
            {summary.data.recent.map((item) => (
              <li key={item.id}>
                <NotificationRow item={item} now={summary.dataUpdatedAt} disabled={busy} onOpen={openItem.mutate} />
              </li>
            ))}
          </ul>
        )}
      </div>
      <Link
        to="/notifications"
        onClick={(event) => {
          setOpen(false);
          onLinkClick(event);
        }}
        className="grid min-h-12 shrink-0 place-items-center border-t font-medium text-primary hover:underline"
      >
        Xem tất cả thông báo
      </Link>
    </>
  );

  if (isDesktop) {
    return (
      <Popover open={open} onOpenChange={setOpen}>
        <PopoverTrigger asChild>{trigger}</PopoverTrigger>
        <PopoverContent align="end" aria-label="Thông báo"
          className="max-h-[min(36rem,var(--radix-popover-content-available-height))] w-96 gap-0 overflow-hidden p-0">
          {content}
        </PopoverContent>
      </Popover>
    );
  }

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>{trigger}</DialogTrigger>
      <DialogContent aria-describedby={undefined}
        className="top-auto bottom-0 left-0 flex max-h-[85dvh] max-w-full translate-x-0 translate-y-0 flex-col gap-0 overflow-hidden rounded-b-none p-0 pb-[env(safe-area-inset-bottom)] sm:max-w-full data-open:slide-in-from-bottom data-closed:slide-out-to-bottom data-open:zoom-in-100 data-closed:zoom-out-100">
        {content}
      </DialogContent>
    </Dialog>
  );
}
