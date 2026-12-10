import { NavLink } from "react-router";
import { type NavItem, quickAddButton, type UserNavGroup } from "@/app/navigation";
import { CurrentUserBlock } from "@/app/layouts/CurrentUserBlock";
import { PermissionHint } from "@/components/common/PermissionGate";
import { Button } from "@/components/ui/button";
import type { CurrentUserResponse } from "@/lib/auth/types";
import { cn } from "@/lib/utils";

interface AppSidebarProps {
  user: CurrentUserResponse;
  /** Các mục của thanh tab, đã bỏ ô `＋` và mục "Thêm". */
  items: readonly NavItem[];
  /** Các nhóm của trang "Thêm" hiện thẳng ra, đã bỏ nhóm rỗng; mục chỉ thiếu quyền bổ sung hiện mờ kèm lý do. */
  groups: readonly UserNavGroup[];
  /** Không có thì không hiện nút "Ghi nhanh" (Nhân công không có mục ghi nhanh nào). */
  onQuickAdd?: () => void;
}

/** Menu bên trái trên máy tính (từ 768px), rộng 240px. */
export function AppSidebar({ user, items, groups, onQuickAdd }: AppSidebarProps) {
  return (
    <aside className="fixed inset-y-0 left-0 hidden w-60 flex-col gap-4 overflow-y-auto border-r bg-background p-4 md:flex">
      <p className="px-2 text-lg font-semibold text-primary">Sổ Tay Nhà Nông</p>

      {onQuickAdd && (
        <Button onClick={onQuickAdd} className="h-11 justify-start">
          <quickAddButton.icon data-icon="inline-start" />
          {quickAddButton.label}
        </Button>
      )}

      <nav aria-label="Điều hướng chính" className="flex flex-col gap-4">
        <ul className="flex flex-col gap-1">
          {items.map((item) => (
            <li key={item.to + item.label}>
              <SidebarLink item={item} />
            </li>
          ))}
        </ul>

        {groups.map((group) => (
          <section key={group.title} className="flex flex-col gap-1">
            <h2 className="px-2 text-xs font-medium text-muted-foreground uppercase">{group.title}</h2>
            <ul className="flex flex-col gap-1">
              {group.items.map((item) => (
                <li key={item.to}>
                  {item.missingPermission ? (
                    <div aria-disabled className="flex min-h-11 items-center gap-3 rounded-md px-2 py-1 text-sm">
                      <item.icon className="size-4 opacity-50" aria-hidden />
                      <span className="flex flex-col">
                        <span className="opacity-50">{item.label}</span>
                        <PermissionHint permission={item.missingPermission} />
                      </span>
                    </div>
                  ) : (
                    <SidebarLink item={item} />
                  )}
                </li>
              ))}
            </ul>
          </section>
        ))}
      </nav>

      <CurrentUserBlock user={user} className="mt-auto" />
    </aside>
  );
}

function SidebarLink({ item }: { item: NavItem }) {
  return (
    <NavLink
      to={item.to}
      end={item.end}
      className={({ isActive }) =>
        cn(
          "flex min-h-11 items-center gap-3 rounded-md px-2 text-sm",
          isActive ? "bg-primary/10 font-medium text-primary" : "text-foreground hover:bg-muted",
        )
      }
    >
      <item.icon className="size-4" aria-hidden />
      {item.label}
    </NavLink>
  );
}
