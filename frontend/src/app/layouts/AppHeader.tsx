import { Link } from "react-router";
import { AccountMenu } from "@/app/layouts/AccountMenu";
import { AppBrand } from "@/app/layouts/AppBrand";
import { NotificationBell } from "@/features/notifications/components/NotificationBell";
import type { CurrentUserResponse } from "@/lib/auth/types";
import { homePathFor } from "@/lib/auth/home-path";
import { cn } from "@/lib/utils";

/**
 * Thanh trên của mọi trang đã đăng nhập, mọi vai trò. Bên trái: tên ứng dụng (điện thoại, Quản trị) hoặc tên và mã hộ
 * (máy tính, đã có menu trái mang tên ứng dụng). Góc phải: chuông thông báo, menu tài khoản.
 */
export function AppHeader({ user, hasSidebar }: { user: CurrentUserResponse; hasSidebar: boolean }) {
  const brand = (
    <Link to={homePathFor(user.role)} className="flex min-h-11 min-w-0 items-center">
      <AppBrand suffix={user.role === "SystemAdmin" ? "Quản trị" : undefined} className="text-lg" />
    </Link>
  );

  return (
    <header className="sticky top-0 z-30 border-b bg-card/95 backdrop-blur supports-[backdrop-filter]:bg-card/85">
      <div className={cn("mx-auto flex h-16 w-full items-center gap-3 px-4", !hasSidebar && "max-w-5xl")}>
        <div className="flex min-w-0 flex-1 items-center">
          {hasSidebar ? (
            <>
              <div className="min-w-0 md:hidden">{brand}</div>
              {user.household && (
                <div className="hidden min-w-0 flex-col md:flex">
                  <span className="truncate font-semibold">{user.household.name}</span>
                  <span className="truncate text-sm text-muted-foreground">{user.household.code}</span>
                </div>
              )}
            </>
          ) : (
            brand
          )}
        </div>
        <NotificationBell />
        <AccountMenu user={user} />
      </div>
    </header>
  );
}
