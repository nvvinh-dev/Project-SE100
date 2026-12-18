import { Outlet } from "react-router";
import { AppBrand } from "@/app/layouts/AppBrand";
import { illustrations } from "@/assets/illustrations";

/**
 * Khung của trang đăng nhập, đăng ký. Minh họa đồng ruộng ở nửa trái (máy tính) hoặc dải trên cùng (điện thoại);
 * phần form nằm trên nền trơn để dễ đọc.
 */
export function AuthLayout() {
  return (
    <main className="min-h-svh bg-card md:grid md:grid-cols-[minmax(0,1fr)_minmax(0,34rem)]">
      <div className="relative h-36 overflow-hidden md:sticky md:top-0 md:h-svh">
        <img src={illustrations.fieldScene} alt="" className="absolute inset-0 size-full object-cover object-[65%_70%]" />
        {/* Dải mờ dần về màu nền form để hình không cắt ngang đột ngột. */}
        <div className="absolute inset-x-0 bottom-0 h-12 bg-linear-to-t from-card to-transparent md:inset-y-0 md:right-0 md:left-auto md:h-auto md:w-16 md:bg-linear-to-l" />
      </div>
      <div className="flex flex-col items-center px-4 pt-2 pb-10 md:justify-center md:px-10 md:py-10">
        <div className="flex w-full max-w-sm flex-col gap-8">
          <AppBrand className="justify-center text-2xl [&_img]:size-10" />
          <Outlet />
        </div>
      </div>
    </main>
  );
}
