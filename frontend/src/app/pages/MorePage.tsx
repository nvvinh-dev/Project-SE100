import { ChevronRightIcon, SearchIcon } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import { CurrentUserBlock } from "@/app/layouts/CurrentUserBlock";
import { moreGroupsFor, type UserNavItem } from "@/app/navigation";
import { PageHeader } from "@/components/common/PageHeader";
import { PermissionHint } from "@/components/common/PermissionGate";
import { Input } from "@/components/ui/input";
import { useCurrentUser } from "@/lib/auth/use-current-user";
import { matchesSearch } from "@/lib/search";
import { cn } from "@/lib/utils";

/**
 * Trang "Thêm" (`/more`): các nhóm chức năng không có trên thanh tab, có ô tìm chức năng để khỏi phải nhớ mục nằm ở nhóm nào.
 * Mục Thành viên hộ chỉ thiếu quyền bổ sung thì hiện mờ kèm lý do; mục bị chặn vì vai trò thì ẩn; nhóm rỗng thì ẩn.
 */
export function MorePage() {
  const { data: user } = useCurrentUser();
  const [search, setSearch] = useState("");
  if (!user) {
    return null;
  }

  const groups = moreGroupsFor(user)
    .map((group) => ({ ...group, items: group.items.filter((item) => matchesSearch(item.label, search)) }))
    .filter((group) => group.items.length > 0);

  return (
    <div className="flex flex-col gap-6">
      <PageHeader title="Thêm" />
      <CurrentUserBlock user={user} />
      <div className="relative">
        <SearchIcon
          className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground"
          aria-hidden
        />
        <Input
          type="search"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
          placeholder="Tìm chức năng"
          aria-label="Tìm chức năng"
          className="h-11 pl-9"
        />
      </div>
      {groups.length === 0 && <p className="text-center text-sm text-muted-foreground">Không có chức năng phù hợp.</p>}
      {groups.map((group) => (
        <section key={group.title} className="flex flex-col gap-2">
          <h2 className="text-sm font-medium text-muted-foreground">{group.title}</h2>
          <ul className="divide-y overflow-hidden rounded-lg border">
            {group.items.map((item) => (
              <li key={item.to}>
                <MoreRow item={item} />
              </li>
            ))}
          </ul>
        </section>
      ))}
    </div>
  );
}

function MoreRow({ item }: { item: UserNavItem }) {
  if (item.missingPermission) {
    return (
      <div aria-disabled className="flex min-h-12 items-center gap-3 px-4 py-2">
        <item.icon className="size-5 text-muted-foreground opacity-50" aria-hidden />
        <span className="flex flex-1 flex-col">
          <span className="opacity-50">{item.label}</span>
          <PermissionHint permission={item.missingPermission} />
        </span>
      </div>
    );
  }

  return (
    <Link to={item.to} className="flex min-h-12 items-center gap-3 px-4 hover:bg-muted">
      <item.icon className={cn("size-5", item.iconClassName)} aria-hidden />
      <span className="flex-1">{item.label}</span>
      <ChevronRightIcon className="size-4 text-muted-foreground" aria-hidden />
    </Link>
  );
}
