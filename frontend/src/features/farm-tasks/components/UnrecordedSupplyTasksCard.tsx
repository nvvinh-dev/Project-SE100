import { PackageIcon } from "lucide-react";
import { Link } from "react-router";
import { Badge } from "@/components/ui/badge";
import { buttonVariants } from "@/components/ui/button";
import { useFarmTasks } from "@/features/farm-tasks/queries";
import { formatFarmTaskTitle } from "@/features/farm-tasks/task-format";
import { useCurrentUser } from "@/lib/auth/use-current-user";
import { formatSeasonName } from "@/lib/format";

/**
 * Khối "Việc xong chưa ghi vật tư" cho trang Hôm nay (FR-TSK-12, BR-TSK-13).
 * Tự ẩn khi không có công việc nào cần bổ sung vật tư hoặc khi người dùng là Nhân công.
 */
export function UnrecordedSupplyTasksCard() {
  const { data: user } = useCurrentUser();
  const isEligible = user !== undefined && user.role !== "Worker";
  const tasksQuery = useFarmTasks(
    { unrecordedSupply: true, page: 1, pageSize: 5 },
    isEligible,
  );

  if (!isEligible || tasksQuery.isPending || tasksQuery.isError) {
    return null;
  }

  const items = tasksQuery.data.items;
  if (items.length === 0) {
    return null;
  }

  return (
    <section className="flex flex-col gap-3 rounded-lg border border-amber-200 bg-amber-50/40 p-4">
      <div className="flex items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          <PackageIcon className="size-4 shrink-0 text-amber-800" aria-hidden />
          <h2 className="font-semibold">Việc xong chưa ghi vật tư</h2>
          <Badge className="bg-amber-100 text-amber-800">{tasksQuery.data.meta.totalCount}</Badge>
        </div>
        <Link
          to="/tasks?unrecordedSupply=true"
          className={buttonVariants({ variant: "ghost", size: "sm", className: "min-h-11" })}
        >
          Xem tất cả
        </Link>
      </div>

      <ul className="divide-y">
        {items.map((task) => (
          <li key={task.id}>
            <Link
              to={`/tasks/${task.id}/result`}
              className="flex min-h-11 flex-col gap-1 py-2.5 text-sm hover:underline"
            >
              <div className="flex flex-wrap items-center justify-between gap-x-2 gap-y-1">
                <div className="flex min-w-0 flex-col">
                  {task.code && <span className="font-mono text-xs text-muted-foreground">{task.code}</span>}
                  <span className="font-medium wrap-anywhere">{formatFarmTaskTitle(task)}</span>
                </div>
                <Badge className="shrink-0 bg-amber-100 text-amber-800">Chưa ghi vật tư</Badge>
              </div>
              <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5 text-xs text-muted-foreground">
                <span>{formatSeasonName(task)}</span>
                {task.assigneeName && <span>· {task.assigneeName}</span>}
              </div>
              {task.unrecordedSupplyNames.length > 0 && (
                <div className="text-xs text-amber-900">
                  Vật tư chưa ghi: {task.unrecordedSupplyNames.join(", ")}
                </div>
              )}
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}
