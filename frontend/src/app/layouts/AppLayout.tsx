import { useRef, useState } from "react";
import { Outlet, ScrollRestoration, useLocation } from "react-router";
import { AppHeader } from "@/app/layouts/AppHeader";
import { AppSidebar } from "@/app/layouts/AppSidebar";
import { BottomNav } from "@/app/layouts/BottomNav";
import { FormLeaveContext, type LeaveGuard, PageTitleContext } from "@/app/layouts/page-context";
import { QuickAddDialog } from "@/app/layouts/QuickAddDialog";
import { navigationFor } from "@/app/navigation";
import { ForbiddenState } from "@/app/pages/ForbiddenState";
import { useRouteHandle } from "@/app/route-handle";
import { checkAccess } from "@/lib/auth/access";
import { useCurrentUser } from "@/lib/auth/use-current-user";
import { cn } from "@/lib/utils";

/** Trang con đọc bằng `useOutletContext`: nút "Ghi nhanh" ở banner trang Hôm nay mở cùng bảng ghi nhanh với thanh tab, menu trái. */
export interface AppOutletContext {
  openQuickAdd?: () => void;
}

/**
 * Khung của mọi trang sau khi đăng nhập: thanh trên có chuông và menu tài khoản ở mọi vai trò. Điện thoại: thanh tab dưới
 * (ẩn ở trang form). Máy tính: menu trái 240px, nội dung rộng tối đa 1024px. Quản trị hệ thống không có menu trái, thanh tab.
 */
export function AppLayout() {
  const { data: user } = useCurrentUser();
  const handle = useRouteHandle();
  const location = useLocation();
  const [quickAddOpen, setQuickAddOpen] = useState(false);
  const [titleSlot, setTitleSlot] = useState<HTMLDivElement | null>(null);
  const leaveGuard = useRef<LeaveGuard | null>(null);

  // RequireAuth chỉ dựng khung này khi đã có người dùng hiện tại.
  if (!user) {
    return null;
  }

  // Trang không được phép: giữ nguyên đường dẫn, không dựng component trang nên không gọi API của trang.
  const access = handle.access ? checkAccess(user, handle.access) : ({ allowed: true } as const);
  const navigation = user.role === "SystemAdmin" ? null : navigationFor(user);
  const openQuickAdd = navigation && navigation.quickAddItems.length > 0 ? () => setQuickAddOpen(true) : undefined;
  const outletContext: AppOutletContext = { openQuickAdd };

  // Ghi nhanh có thể mở lại cùng URL. Mỗi lần mở form cần dữ liệu ban đầu và requestId riêng.
  const content = access.allowed ? (
    <Outlet key={handle.form ? location.key : undefined} context={outletContext} />
  ) : (
    <ForbiddenState role={user.role} missingPermission={access.missingPermission} />
  );

  const showBottomNav = navigation && !handle.form;

  return (
    <FormLeaveContext value={leaveGuard}>
      <ScrollRestoration />
      {navigation && <AppSidebar items={navigation.sidebarItems} groups={navigation.groups} onQuickAdd={openQuickAdd} />}
      <div className={cn(navigation && "md:pl-60")}>
        <AppHeader user={user} titleRef={setTitleSlot} />
        <main
          className={cn(
            "mx-auto w-full max-w-5xl p-4 md:py-6",
            // Chừa chỗ cho thanh tab cố định ở đáy (64px cộng vùng an toàn) để nội dung cuối trang không bị che.
            showBottomNav && "pb-[calc(5rem+env(safe-area-inset-bottom))] md:pb-6",
          )}
        >
          <PageTitleContext value={titleSlot}>{content}</PageTitleContext>
        </main>
      </div>
      {showBottomNav && <BottomNav entries={navigation.tabs} onQuickAdd={() => setQuickAddOpen(true)} />}
      {navigation && <QuickAddDialog open={quickAddOpen} onOpenChange={setQuickAddOpen} items={navigation.quickAddItems} />}
    </FormLeaveContext>
  );
}
