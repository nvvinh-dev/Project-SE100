import { useState } from "react";
import { Outlet, ScrollRestoration } from "react-router";
import { AppHeader } from "@/app/layouts/AppHeader";
import { AppSidebar } from "@/app/layouts/AppSidebar";
import { BottomNav } from "@/app/layouts/BottomNav";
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
  const [quickAddOpen, setQuickAddOpen] = useState(false);

  // RequireAuth chỉ dựng khung này khi đã có người dùng hiện tại.
  if (!user) {
    return null;
  }

  // Trang không được phép: giữ nguyên đường dẫn, không dựng component trang nên không gọi API của trang.
  const access = handle.access ? checkAccess(user, handle.access) : ({ allowed: true } as const);
  const navigation = user.role === "SystemAdmin" ? null : navigationFor(user);
  const openQuickAdd = navigation && navigation.quickAddItems.length > 0 ? () => setQuickAddOpen(true) : undefined;
  const outletContext: AppOutletContext = { openQuickAdd };

  const content = access.allowed ? (
    <Outlet context={outletContext} />
  ) : (
    <ForbiddenState role={user.role} missingPermission={access.missingPermission} />
  );

  // Sang trang mới thì cuộn lên đầu trang; quay lại bằng nút Back thì về đúng vị trí cũ.
  const scrollRestoration = <ScrollRestoration />;

  if (!navigation) {
    return (
      <>
        {scrollRestoration}
        <AppHeader user={user} hasSidebar={false} />
        <main className="mx-auto w-full max-w-5xl p-4 md:py-6">{content}</main>
      </>
    );
  }

  const showBottomNav = !handle.form;

  return (
    <>
      {scrollRestoration}
      <AppSidebar items={navigation.sidebarItems} groups={navigation.groups} onQuickAdd={openQuickAdd} />
      <div className="md:pl-60">
        <AppHeader user={user} hasSidebar />
        <main
          className={cn(
            "mx-auto w-full max-w-5xl p-4 md:py-6",
            // Chừa chỗ cho thanh tab cố định ở đáy (64px cộng vùng an toàn) để nội dung cuối trang không bị che.
            showBottomNav && "pb-[calc(5rem+env(safe-area-inset-bottom))] md:pb-6",
          )}
        >
          {content}
        </main>
      </div>
      {showBottomNav && <BottomNav entries={navigation.tabs} onQuickAdd={() => setQuickAddOpen(true)} />}
      <QuickAddDialog open={quickAddOpen} onOpenChange={setQuickAddOpen} items={navigation.quickAddItems} />
    </>
  );
}
