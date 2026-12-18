import { illustrations } from "@/assets/illustrations";
import { cn } from "@/lib/utils";

/** Tên ứng dụng ở đầu menu trái, khi chờ tải trang và trên màn hình khách. */
export function AppBrand({ className }: { className?: string }) {
  return (
    <span className={cn("flex min-w-0 items-center gap-2 font-semibold text-primary", className)}>
      <img src={illustrations.logo} alt="" className="size-8 shrink-0" />
      <span className="truncate">Sổ Tay Nhà Nông</span>
    </span>
  );
}
