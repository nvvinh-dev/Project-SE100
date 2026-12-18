import { useQueries } from "@tanstack/react-query";
import { CalendarDaysIcon, CircleCheckIcon, CircleIcon } from "lucide-react";
import type { ComponentType, ReactNode } from "react";
import { Link, Navigate, useOutletContext } from "react-router";
import type { AppOutletContext } from "@/app/layouts/AppLayout";
import { quickAddButton } from "@/app/navigation";
import { illustrations } from "@/assets/illustrations";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { LoadingState } from "@/components/common/LoadingState";
import { PageHeader } from "@/components/common/PageHeader";
import { Button, buttonVariants } from "@/components/ui/button";
import { AskAssistantCard } from "@/features/ai/components/AskAssistantCard";
import { TodayTasksCard } from "@/features/farm-tasks/components/TodayTasksCard";
import { DebtsCard } from "@/features/sales/components/DebtsCard";
import { ActiveSeasonsCard } from "@/features/seasons/components/ActiveSeasonsCard";
import { LowStockCard } from "@/features/supplies/components/LowStockCard";
import { apiClient, type ResponseEnvelope } from "@/lib/api-client";
import { ACCESS, type Access, canAccess } from "@/lib/auth/access";
import { homePathFor } from "@/lib/auth/home-path";
import { useCurrentUser } from "@/lib/auth/use-current-user";
import type { CurrentUserResponse } from "@/lib/auth/types";
import { formatWeekdayDate, greetingOf, shortNameOf } from "@/lib/format";
import { cn } from "@/lib/utils";

interface TodayBlock {
  key: string;
  access: Access;
  /** Component do người phụ trách module viết trong thư mục module; chưa có thì để `null`. */
  component: ComponentType | null;
  /** Màn hình rộng (từ `lg`) xếp hai cột: cột chính bên trái, cột phụ bên phải, khối `full` trải cả hai cột ở dưới. */
  column: "main" | "side" | "full";
}

// Thứ tự cố định của trang "Hôm nay". Khối đọc dữ liệu trong phạm vi làm việc thì tự lọc theo phạm vi,
// tự hiện đang tải và lỗi của mình nên một khối lỗi không làm hỏng các khối khác.
const blocks: readonly TodayBlock[] = [
  { key: "tasks", access: ACCESS.household, component: TodayTasksCard, column: "main" },
  { key: "active-seasons", access: ACCESS.household, component: ActiveSeasonsCard, column: "side" },
  { key: "low-stock", access: ACCESS.household, component: LowStockCard, column: "side" },
  { key: "debts", access: ACCESS.financeManager, component: DebtsCard, column: "full" },
  { key: "ask-assistant", access: ACCESS.household, component: AskAssistantCard, column: "full" },
];

/** Trang "Hôm nay" (`/`) của Chủ hộ, Thành viên hộ. Nhân công, Quản trị mở `/` thì chuyển tới trang đầu của mình. */
export function TodayPage() {
  const { data: user } = useCurrentUser();
  if (!user) {
    return null;
  }

  if (user.role !== "Owner" && user.role !== "Member") {
    return <Navigate to={homePathFor(user.role)} replace />;
  }

  const visibleBlocks = blocks.filter((block) => block.component !== null && canAccess(user, block.access));
  const renderColumn = (column: TodayBlock["column"]) =>
    visibleBlocks
      .filter((block) => block.column === column)
      .map(({ key, component: Block }) => Block && <Block key={key} />);
  // Điện thoại một cột theo đúng thứ tự khai báo; màn hình rộng hai cột. Trình đọc màn hình đọc cột trái rồi cột phải.
  const blockList = (
    <div className="flex flex-col gap-4 lg:grid lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)] lg:items-start lg:gap-5">
      <div className="flex flex-col gap-4 empty:hidden lg:gap-5">{renderColumn("main")}</div>
      <div className="flex flex-col gap-4 empty:hidden lg:gap-5">{renderColumn("side")}</div>
      <div className="flex flex-col gap-4 empty:hidden lg:col-span-2 lg:gap-5">{renderColumn("full")}</div>
    </div>
  );

  return (
    <div className="flex flex-col gap-5">
      <PageHeader title="Hôm nay" />
      <TodayBanner user={user} />
      {/* Chỉ Chủ hộ tạo được thửa, cây, mùa vụ nên danh sách "Bắt đầu" chỉ hiện với Chủ hộ. */}
      {user.role === "Owner" ? <OwnerContent blocks={blockList} /> : blockList}
    </div>
  );
}

/**
 * Banner đầu trang: minh họa đồng ruộng, lời chào theo buổi kèm tên gọi, thứ và ngày theo giờ Việt Nam, tên hộ.
 * Máy tính có thêm nút "Ghi nhanh"; điện thoại đã có nút ＋ giữa thanh tab nên banner giữ thấp để thấy ngay việc cần làm.
 */
function TodayBanner({ user }: { user: CurrentUserResponse }) {
  const { openQuickAdd } = useOutletContext<AppOutletContext>();
  const now = new Date();

  return (
    <section className="relative isolate overflow-hidden rounded-2xl border bg-card">
      <img
        src={illustrations.fieldScene}
        alt=""
        className="absolute inset-y-0 right-0 -z-10 h-full w-[85%] object-cover object-[75%_65%] md:w-[70%]"
      />
      {/* Nền đặc phía chữ, mờ dần sang hình: chữ luôn đủ tương phản dù hình phía sau sáng hay tối. */}
      <div className="absolute inset-0 -z-10 bg-linear-to-r from-card from-45% via-card/85 via-60% to-card/0 md:from-35% md:via-50%" />
      <div className="flex flex-col gap-1 p-4 md:gap-2 md:p-6">
        <p className="flex items-center gap-1.5 text-sm text-muted-foreground">
          <CalendarDaysIcon className="size-4 shrink-0" aria-hidden />
          {formatWeekdayDate(now)}
        </p>
        <p className="text-xl font-bold break-words md:text-3xl">
          {greetingOf(now)}, {shortNameOf(user.fullName)}!
        </p>
        {user.household && <p className="truncate text-sm text-muted-foreground md:text-base">{user.household.name}</p>}
        {openQuickAdd && (
          <Button size="lg" className="mt-3 hidden self-start md:inline-flex" onClick={openQuickAdd}>
            <quickAddButton.icon data-icon="inline-start" />
            {quickAddButton.label}
          </Button>
        )}
      </div>
    </section>
  );
}

// Chỉ cần biết hộ đã có bản ghi nào chưa: lấy một dòng, đọc tổng số ở meta.
async function getCount(path: string): Promise<number> {
  const response = await apiClient.get<ResponseEnvelope<unknown[]>>(path, { params: { pageSize: 1 } });
  return response.data.meta?.totalCount ?? 0;
}

// Mỗi khóa nằm dưới khóa gốc của module ("plots", "crops", "seasons") nên tạo bản ghi xong thì tự làm mới.
const steps = [
  { key: "plots", name: "Thửa đất", action: "Tạo thửa đất", to: "/plots/new" },
  { key: "crops", name: "Cây trồng", action: "Tạo cây trồng", to: "/crops/new" },
  { key: "seasons", name: "Mùa vụ", action: "Tạo mùa vụ", to: "/seasons/new" },
] as const;

/**
 * Hộ mới chưa đủ thửa đất, cây trồng, mùa vụ thì danh sách "Bắt đầu" thay cho các khối;
 * đủ cả ba bước thì chỉ hiện các khối.
 */
function OwnerContent({ blocks: blockList }: { blocks: ReactNode }) {
  const counts = useQueries({
    queries: steps.map((step) => ({
      queryKey: [step.key, "count"],
      queryFn: () => getCount(`/${step.key}`),
    })),
  });

  const header = (
    <div>
      <h2 className="font-semibold">Bắt đầu</h2>
      <p className="text-sm text-muted-foreground">Ba bước để bắt đầu ghi chép mùa vụ đầu tiên.</p>
    </div>
  );

  // Chưa biết hộ đã có dữ liệu hay chưa thì không hiện nút "Tạo ...": hộ đã có sẽ thấy nút sai trong lúc chờ.
  if (counts.some((count) => count.isPending)) {
    return (
      <section className="flex flex-col gap-3 rounded-lg border p-4">
        {header}
        <LoadingState rows={3} />
      </section>
    );
  }

  // Không biết hộ mới hay cũ thì vẫn hiện các khối để Chủ hộ dùng được trang. Lần tải lại ngầm bị lỗi mà vẫn còn
  // số đếm của lần trước thì dùng số đó, để hộ đã có dữ liệu không thấy lại danh sách "Bắt đầu".
  const failed = counts.find((count) => count.isError && count.data === undefined);
  if (failed) {
    return (
      <>
        <section className="flex flex-col gap-3 rounded-lg border p-4">
          {header}
          <ErrorAlert
            error={failed.error}
            onRetry={() => {
              for (const count of counts) {
                if (count.isError) void count.refetch();
              }
            }}
          />
        </section>
        {blockList}
      </>
    );
  }

  const done = counts.map((count) => (count.data ?? 0) > 0);
  if (done.every(Boolean)) {
    return blockList;
  }

  return (
    <section className="flex flex-col gap-3 rounded-lg border p-4">
      {header}
      <ol className="flex flex-col gap-2">
        {steps.map((step, index) => (
          <li key={step.to} className="flex min-h-11 items-center gap-3">
            {done[index] ? (
              <CircleCheckIcon className="size-5 shrink-0 text-primary" aria-label="Đã xong" />
            ) : (
              <CircleIcon className="size-5 shrink-0 text-muted-foreground" aria-label="Chưa làm" />
            )}
            <span className={cn("flex-1", done[index] && "text-muted-foreground line-through")}>
              {index + 1}. {step.name}
            </span>
            {!done[index] && (
              <Link to={step.to} className={buttonVariants({ size: "sm", className: "h-11" })}>
                {step.action}
              </Link>
            )}
          </li>
        ))}
      </ol>
    </section>
  );
}
