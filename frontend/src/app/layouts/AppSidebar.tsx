import { NavLink } from "react-router";
import { AppBrand } from "@/app/layouts/AppBrand";
import { useFormNavigation } from "@/app/layouts/page-context";
import { type NavItem, quickAddButton, type UserNavGroup } from "@/app/navigation";
import { PermissionHint } from "@/components/common/PermissionGate";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";

interface AppSidebarProps {
  /** Các mục của thanh tab, đã bỏ ô `＋` và mục "Thêm". */
  items: readonly NavItem[];
  /** Các nhóm của trang "Thêm" hiện thẳng ra, đã bỏ nhóm rỗng; mục chỉ thiếu quyền bổ sung hiện mờ kèm lý do. */
  groups: readonly UserNavGroup[];
  /** Không có thì không hiện nút "Ghi nhanh" (Nhân công không có mục ghi nhanh nào). */
  onQuickAdd?: () => void;
}

/**
 * Menu bên trái trên máy tính (từ 768px), rộng 240px: tên ứng dụng, "Ghi nhanh", các mục có biểu tượng kèm nhãn theo nhóm.
 * Người đang đăng nhập và nút đăng xuất nằm ở menu tài khoản của thanh trên (D-58).
 */
export function AppSidebar({ items, groups, onQuickAdd }: AppSidebarProps) {
  return (
    <aside className="fixed top-(--offline-height) bottom-0 left-0 hidden w-60 flex-col border-r bg-card md:flex">
      <div className="flex h-16 shrink-0 items-center border-b px-4">
        <AppBrand className="text-lg" />
      </div>

      <div className="flex flex-1 flex-col gap-4 overflow-y-auto p-3">
        {onQuickAdd && (
          <Button onClick={onQuickAdd} size="lg" className="justify-start">
            <quickAddButton.icon data-icon="inline-start" />
            {quickAddButton.label}
          </Button>
        )}

        <nav aria-label="Điều hướng chính" className="flex flex-col gap-3">
          <ul className="flex flex-col gap-0.5">
            {items.map((item) => (
              <li key={item.to + item.label}>
                <SidebarLink item={item} />
              </li>
            ))}
          </ul>

          {groups.map((group) => (
            <section key={group.title} className="flex flex-col gap-0.5 border-t pt-3">
              <h2 className="px-3 pb-1 text-xs font-semibold text-muted-foreground">{group.title}</h2>
              <ul className="flex flex-col gap-0.5">
                {group.items.map((item) => (
                  <li key={item.to}>
                    {item.missingPermission ? (
                      <div aria-disabled className="flex min-h-11 items-center gap-3 rounded-lg px-3 py-1 text-sm">
                        <item.icon className="size-5 shrink-0 text-muted-foreground opacity-50" aria-hidden />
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
      </div>
    </aside>
  );
}

function SidebarLink({ item }: { item: NavItem }) {
  const { onLinkClick } = useFormNavigation();
  return (
    <NavLink
      to={item.to}
      onClick={onLinkClick}
      end={item.end}
      className={({ isActive }) =>
        cn(
          "flex min-h-11 items-center gap-3 rounded-lg px-3 text-[0.9375rem] transition-colors",
          isActive ? "bg-muted font-semibold text-primary" : "text-foreground hover:bg-muted",
        )
      }
    >
      {({ isActive }) => (
        <>
          <item.icon className={cn("size-5 shrink-0", !isActive && item.iconClassName)} aria-hidden />
          {item.label}
        </>
      )}
    </NavLink>
  );
}
