import { ProtectedImage } from "@/components/common/ProtectedImage";
import { initialOf } from "@/lib/format";
import { cn } from "@/lib/utils";

interface UserAvatarProps {
  fullName: string;
  /** Có cả `userId` và `avatarVersion` thì tải ảnh qua backend; thiếu một trong hai thì hiện chữ cái đầu. */
  userId?: string;
  /** `avatarVersion` trong `me`, danh sách người trong hộ: đổi giá trị thì tải lại ảnh (FR-AUTH-08). */
  avatarVersion?: string | null;
  size?: "sm" | "md" | "lg" | "xl";
  className?: string;
}

const sizeClasses = {
  sm: "size-8 text-sm",
  md: "size-10 text-base",
  lg: "size-14 text-xl",
  xl: "size-24 text-4xl",
} as const;

/**
 * Ảnh đại diện của một tài khoản. Chưa có ảnh, đang tải hoặc không tải được thì hiện chữ cái đầu của tên gọi trên nền nút chính.
 * Hình chỉ để nhận diện nên ẩn với trình đọc màn hình; nơi đặt hình tự ghi họ tên bên cạnh hoặc trong nhãn nút.
 */
export function UserAvatar({ fullName, userId, avatarVersion, size = "md", className }: UserAvatarProps) {
  const classes = cn("inline-flex shrink-0 items-center justify-center rounded-full select-none", sizeClasses[size], className);
  const initials = (
    <span aria-hidden className={cn(classes, "bg-primary font-semibold text-primary-foreground")}>
      {initialOf(fullName)}
    </span>
  );

  if (!userId || !avatarVersion) {
    return initials;
  }

  return (
    <span aria-hidden className={cn(classes, "overflow-hidden bg-muted")}>
      <ProtectedImage src={`/avatars/${userId}`} version={avatarVersion} alt="" className="size-full" fallback={initials} />
    </span>
  );
}
