import { illustrations } from "@/assets/illustrations";
import { cn } from "@/lib/utils";

/** Biểu tượng kèm tên ứng dụng: đầu menu trái, thanh trên của điện thoại và Quản trị, trang đăng nhập. */
export function AppBrand({ className, suffix }: { className?: string; suffix?: string }) {
  return (
    <span className={cn("flex min-w-0 items-center gap-2 font-semibold text-primary", className)}>
      <img src={illustrations.logo} alt="" className="size-8 shrink-0" />
      <span className="truncate">
        Sổ Tay Nhà Nông
        {suffix && <span className="font-normal text-muted-foreground"> · {suffix}</span>}
      </span>
    </span>
  );
}
