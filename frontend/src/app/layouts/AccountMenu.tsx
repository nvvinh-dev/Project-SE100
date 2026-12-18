import { ChevronDownIcon, CircleUserIcon, KeyRoundIcon, Loader2Icon, LogOutIcon } from "lucide-react";
import { useNavigate } from "react-router";
import { useFormNavigation } from "@/app/layouts/page-context";
import { showError } from "@/components/common/toast";
import { UserAvatar } from "@/components/common/UserAvatar";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { useLogout } from "@/features/auth/queries";
import type { CurrentUserResponse } from "@/lib/auth/types";
import { userRoleLabels } from "@/lib/enum-labels";

/**
 * Menu tài khoản ở góc phải thanh trên: ảnh đại diện, từ `md` thêm họ tên và vai trò. Mở ra có họ tên đầy đủ, vai trò,
 * "Thông tin cá nhân", "Đổi mật khẩu", "Đăng xuất" để máy dùng chung trong hộ dễ đổi người (FR-AUTH-04).
 */
export function AccountMenu({ user }: { user: CurrentUserResponse }) {
  const logout = useLogout();
  const { leaveForm } = useFormNavigation();
  const navigate = useNavigate();
  const roleLabel = userRoleLabels[user.role];

  return (
    <DropdownMenu>
      <DropdownMenuTrigger
        aria-label={`Tài khoản: ${user.fullName}, ${roleLabel}`}
        disabled={logout.isPending}
        className="flex min-h-11 max-w-64 items-center gap-2 rounded-full p-0.5 outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/30 md:rounded-xl md:py-1 md:pr-2 md:pl-1"
      >
        {logout.isPending ? (
          <Loader2Icon className="size-10 animate-spin" aria-hidden />
        ) : (
          <UserAvatar fullName={user.fullName} userId={user.id} avatarVersion={user.avatarVersion} />
        )}
        <span className="hidden min-w-0 flex-col text-left md:flex">
          <span className="truncate text-sm font-semibold">{user.fullName}</span>
          <span className="truncate text-xs text-muted-foreground">{roleLabel}</span>
        </span>
        <ChevronDownIcon className="hidden size-4 shrink-0 text-muted-foreground md:block" aria-hidden />
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" sideOffset={8} className="w-72 max-w-[calc(100vw-2rem)] p-1.5">
        <DropdownMenuLabel className="flex items-center gap-3 px-2 py-2 text-base font-normal">
          <UserAvatar fullName={user.fullName} userId={user.id} avatarVersion={user.avatarVersion} size="lg" />
          <span className="flex min-w-0 flex-col">
            <span className="font-semibold break-words text-foreground">{user.fullName}</span>
            <span className="text-sm text-muted-foreground">{roleLabel}</span>
            {user.household && <span className="text-sm break-words text-muted-foreground">{user.household.name}</span>}
          </span>
        </DropdownMenuLabel>
        <DropdownMenuSeparator />
        <DropdownMenuItem
          className="min-h-11 text-[0.9375rem]"
          onSelect={() => leaveForm(() => void navigate("/account"))}
        >
          <CircleUserIcon aria-hidden />
          Thông tin cá nhân
        </DropdownMenuItem>
        <DropdownMenuItem
          className="min-h-11 text-[0.9375rem]"
          onSelect={() => leaveForm(() => void navigate("/account#doi-mat-khau"))}
        >
          <KeyRoundIcon aria-hidden />
          Đổi mật khẩu
        </DropdownMenuItem>
        <DropdownMenuSeparator />
        <DropdownMenuItem
          variant="destructive"
          className="min-h-11 text-[0.9375rem]"
          disabled={logout.isPending}
          onSelect={() => leaveForm(() => logout.mutate(undefined, { onError: showError }))}
        >
          <LogOutIcon aria-hidden />
          Đăng xuất
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
