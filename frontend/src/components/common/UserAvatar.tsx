import { initialOf } from "@/lib/format";
import { cn } from "@/lib/utils";

interface UserAvatarProps {
  fullName: string;
  size?: "sm" | "md" | "lg";
  className?: string;
}

const sizeClasses = {
  sm: "size-8 text-sm",
  md: "size-10 text-base",
  lg: "size-14 text-xl",
} as const;

/**
 * Ảnh đại diện của một tài khoản. Chưa có ảnh thì hiện chữ cái đầu của tên gọi trên nền nút chính.
 * Hình chỉ để nhận diện nên ẩn với trình đọc màn hình; nơi đặt hình tự ghi họ tên bên cạnh hoặc trong nhãn nút.
 */
export function UserAvatar({ fullName, size = "md", className }: UserAvatarProps) {
  return (
    <span
      aria-hidden
      className={cn(
        "inline-flex shrink-0 items-center justify-center rounded-full bg-primary font-semibold text-primary-foreground select-none",
        sizeClasses[size],
        className,
      )}
    >
      {initialOf(fullName)}
    </span>
  );
}
