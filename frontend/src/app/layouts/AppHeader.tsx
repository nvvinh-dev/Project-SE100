import type { Ref } from "react";
import { AccountMenu } from "@/app/layouts/AccountMenu";
import { AppBrand } from "@/app/layouts/AppBrand";
import { NotificationBell } from "@/features/notifications/components/NotificationBell";
import type { CurrentUserResponse } from "@/lib/auth/types";
import { cn } from "@/lib/utils";

/** PageHeader đặt tiêu đề vào thanh trên. Khi trang đang tải thì hiện tên ứng dụng. */
export function AppHeader({ user, titleRef }: { user: CurrentUserResponse; titleRef: Ref<HTMLDivElement> }) {
  return (
    <header className="sticky top-(--offline-height) z-30 border-b bg-card/95 backdrop-blur supports-[backdrop-filter]:bg-card/85">
      <div className={cn("mx-auto flex h-16 w-full items-center gap-3 px-4", user.role === "SystemAdmin" && "max-w-5xl")}>
        <div className="min-w-0 flex-1">
          <div ref={titleRef} className="peer flex items-center gap-2 [&>[data-slot=dropdown-menu-trigger]]:order-last" />
          <AppBrand className="hidden text-lg peer-empty:flex" />
        </div>
        <NotificationBell />
        <AccountMenu user={user} />
      </div>
    </header>
  );
}
