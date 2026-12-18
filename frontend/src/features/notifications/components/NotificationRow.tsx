import {
  CalendarClockIcon, CircleXIcon, ClipboardCheckIcon, ClipboardListIcon,
  ClockAlertIcon, PackageMinusIcon, PackageSearchIcon, PencilIcon, ShieldCheckIcon,
  SproutIcon, UserRoundCheckIcon, WheatIcon, type LucideIcon,
} from "lucide-react";
import { relativeTime } from "@/features/notifications/notification-display";
import type { NotificationListItem } from "@/features/notifications/types";
import type { NotificationType } from "@/lib/enums";
import { cn } from "@/lib/utils";

const icons: Record<NotificationType, LucideIcon> = {
  TaskAssigned: ClipboardListIcon,
  TaskUpdated: PencilIcon,
  TaskCancelled: CircleXIcon,
  TaskAccepted: UserRoundCheckIcon,
  TaskRejected: CircleXIcon,
  TaskCompleted: ClipboardCheckIcon,
  TaskDueSoon: CalendarClockIcon,
  TaskOverdue: ClockAlertIcon,
  TaskUnrecordedSupply: PackageSearchIcon,
  LowStock: PackageMinusIcon,
  HarvestUpcoming: WheatIcon,
  SeasonAssigned: SproutIcon,
  PermissionsChanged: ShieldCheckIcon,
};

interface Props {
  item: NotificationListItem;
  now: number;
  disabled: boolean;
  onOpen: (item: NotificationListItem) => void;
}

export function NotificationRow({ item, now, disabled, onOpen }: Props) {
  const Icon = icons[item.type];
  return (
    <button
      type="button"
      disabled={disabled}
      onClick={() => onOpen(item)}
      className={cn("flex w-full items-start gap-3 px-4 py-3 text-left text-sm hover:bg-accent focus-visible:outline-offset-[-2px]",
        !item.readAt && "bg-primary/5")}
    >
      <span className="grid size-9 shrink-0 place-items-center rounded-full bg-secondary text-primary">
        <Icon aria-hidden className="size-5" />
      </span>
      <span className="min-w-0 flex-1">
        <span className={cn("block wrap-anywhere", !item.readAt && "font-medium")}>{item.message}</span>
        <time className="mt-1 block text-xs text-muted-foreground" dateTime={item.createdAt}>
          {relativeTime(item.createdAt, now)}
        </time>
      </span>
      {!item.readAt && (
        <span className="mt-1.5 size-2 shrink-0 rounded-full bg-primary">
          <span className="sr-only">Chưa đọc</span>
        </span>
      )}
    </button>
  );
}
