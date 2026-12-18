import { ChevronRightIcon } from "lucide-react";
import { Link, useMatch } from "react-router";
import { useFormNavigation } from "@/app/layouts/page-context";
import type { UserNavItem } from "@/app/navigation";
import { PermissionHint } from "@/components/common/PermissionGate";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { cn } from "@/lib/utils";

interface QuickAddDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Các nút người dùng được thấy, đã lọc theo quyền; nút chỉ thiếu quyền bổ sung thì hiện mờ kèm lý do. */
  items: readonly UserNavItem[];
}

// Các nút ghi dữ liệu thuộc một mùa vụ: mở bảng từ trang mùa vụ thì chọn sẵn mùa vụ đó, khỏi chọn lại.
const SEASON_SCOPED_PATHS = ["/tasks", "/harvests/new", "/sales/new", "/expenses/new"];

function withSeason(to: string, seasonId: string | undefined): string {
  if (!seasonId || !SEASON_SCOPED_PATHS.includes(to.split("?")[0])) {
    return to;
  }
  return `${to}${to.includes("?") ? "&" : "?"}seasonId=${encodeURIComponent(seasonId)}`;
}

/** Bảng ghi nhanh "＋": mỗi nút lớn một dòng, đi thẳng tới form. */
export function QuickAddDialog({ open, onOpenChange, items }: QuickAddDialogProps) {
  // "/seasons/new" cũng khớp mẫu này nhưng chưa có mùa vụ nào để chọn sẵn.
  const seasonMatch = useMatch("/seasons/:id/*");
  const { onLinkClick } = useFormNavigation();
  const seasonId = seasonMatch?.params.id === "new" ? undefined : seasonMatch?.params.id;

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="gap-4">
        <DialogHeader>
          <DialogTitle>Ghi nhanh</DialogTitle>
          <DialogDescription className="sr-only">Chọn việc cần ghi.</DialogDescription>
        </DialogHeader>
        <nav aria-label="Ghi nhanh">
          <ul className="flex flex-col gap-2">
            {items.map((item) => (
              <li key={item.to}>
                {item.missingPermission ? (
                  <div aria-disabled className="flex min-h-14 items-center gap-3 rounded-lg border px-4 py-2">
                    <span className="flex size-9 items-center justify-center rounded-lg bg-muted">
                      <item.icon className="size-5 text-muted-foreground opacity-50" aria-hidden />
                    </span>
                    <span className="flex flex-1 flex-col">
                      <span className="font-medium opacity-50">{item.label}</span>
                      <PermissionHint permission={item.missingPermission} />
                    </span>
                  </div>
                ) : (
                <Link
                  to={withSeason(item.to, seasonId)}
                  onClick={(event) => {
                    onLinkClick(event);
                    onOpenChange(false);
                  }}
                  className="flex min-h-14 items-center gap-3 rounded-lg border bg-card px-4 font-medium hover:bg-muted"
                >
                  <span className="flex size-9 items-center justify-center rounded-lg bg-muted">
                    <item.icon className={cn("size-5", item.iconClassName)} aria-hidden />
                  </span>
                  <span className="flex-1">{item.label}</span>
                  <ChevronRightIcon className="size-4 text-muted-foreground" aria-hidden />
                </Link>
                )}
              </li>
            ))}
          </ul>
        </nav>
      </DialogContent>
    </Dialog>
  );
}
