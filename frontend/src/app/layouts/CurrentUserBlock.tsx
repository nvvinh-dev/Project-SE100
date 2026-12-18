import { Loader2Icon, LogOutIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { showError } from "@/components/common/toast";
import { UserAvatar } from "@/components/common/UserAvatar";
import { useLogout } from "@/features/auth/queries";
import type { CurrentUserResponse } from "@/lib/auth/types";
import { userRoleLabels } from "@/lib/enum-labels";
import { cn } from "@/lib/utils";

interface CurrentUserBlockProps {
  user: CurrentUserResponse;
  className?: string;
}

/**
 * Người đang đăng nhập: ảnh đại diện, họ tên, vai trò, nút "Đăng xuất". Đặt ở đầu trang "Thêm" để máy dùng chung trong hộ
 * dễ đổi người, và người dùng biết mình đang là ai; trên máy tính phần này nằm trong menu tài khoản ở thanh trên.
 */
export function CurrentUserBlock({ user, className }: CurrentUserBlockProps) {
  const logout = useLogout();

  return (
    <section aria-label="Tài khoản đang đăng nhập" className={cn("flex flex-wrap items-center gap-3 rounded-lg border p-3", className)}>
      <UserAvatar fullName={user.fullName} userId={user.id} avatarVersion={user.avatarVersion} />
      <div className="min-w-32 flex-1">
        {user.code && <span className="block font-mono text-xs break-all text-muted-foreground">{user.code}</span>}
        <p className="truncate font-medium">{user.fullName}</p>
        <p className="truncate text-sm text-muted-foreground">{userRoleLabels[user.role]}</p>
      </div>
      <Button
        type="button"
        variant="outline"
        size="sm"
        className="h-11 shrink-0 md:h-8"
        disabled={logout.isPending}
        onClick={() => logout.mutate(undefined, { onError: showError })}
      >
        {logout.isPending ? (
          <Loader2Icon className="animate-spin" data-icon="inline-start" />
        ) : (
          <LogOutIcon data-icon="inline-start" />
        )}
        Đăng xuất
      </Button>
    </section>
  );
}
