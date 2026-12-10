import type { ReactNode } from "react";
import { missingPermissionText } from "@/lib/auth/access";
import type { ExtraPermission } from "@/lib/enums";
import { cn } from "@/lib/utils";

interface PermissionGateProps {
  /** Kết quả kiểm tra quyền của người dùng hiện tại, tính bằng hàm điều kiện quyền dùng chung. */
  allowed: boolean;
  children: ReactNode;
  /**
   * Thành viên hộ chỉ thiếu quyền bổ sung này: hiện nội dung mờ, không bấm được, kèm dòng "Cần quyền ..., do Chủ hộ bật."
   * thay vì ẩn, để người dùng biết chức năng có tồn tại. Truyền `missingPermissionFor(user, access)`.
   */
  missingPermission?: ExtraPermission | null;
  /** Nội dung thay thế khi bị chặn vì vai trò hoặc trạng thái; mặc định không hiện gì. */
  fallback?: ReactNode;
  className?: string;
}

/** Ẩn hoặc khóa nội dung theo quyền. Chỉ để tiện dùng: backend vẫn kiểm tra quyền ở mọi API (NFR-04). */
export function PermissionGate({ allowed, children, missingPermission = null, fallback = null, className }: PermissionGateProps) {
  if (allowed) {
    return children;
  }
  if (missingPermission) {
    return (
      <div className={cn("flex flex-col gap-1", className)}>
        {/* inert: không bấm, không lấy focus được bằng bàn phím. */}
        <div inert aria-disabled className="pointer-events-none opacity-50">
          {children}
        </div>
        <PermissionHint permission={missingPermission} />
      </div>
    );
  }
  return fallback;
}

/** Dòng "Cần quyền ..., do Chủ hộ bật." dưới nút, mục bị khóa vì thiếu quyền bổ sung. */
export function PermissionHint({ permission, className }: { permission: ExtraPermission; className?: string }) {
  return <p className={cn("text-xs text-muted-foreground", className)}>{missingPermissionText(permission)}</p>;
}
