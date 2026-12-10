import {
  ChevronRightIcon,
  ClipboardCheckIcon,
  PackageIcon,
  SproutIcon,
  WalletIcon,
} from "lucide-react";
import { Link } from "react-router";
import { EmptyState } from "@/components/common/EmptyState";
import { PageHeader } from "@/components/common/PageHeader";
import { Badge } from "@/components/ui/badge";
import { PermissionHint } from "@/components/common/PermissionGate";
import { ACCESS, shownTo } from "@/lib/auth/access";
import { useCurrentUser } from "@/lib/auth/use-current-user";
import { reportTypeLabels } from "@/lib/enum-labels";

const reportCards = [
  {
    type: "Production" as const,
    to: "/reports/production",
    description: "Sản lượng thực tế, độ lệch mục tiêu, năng suất và so với mùa trước.",
    icon: SproutIcon,
    access: ACCESS.household,
    available: true,
  },
  {
    type: "FarmTask" as const,
    to: "/reports/farm-tasks",
    description: "Thống kê công việc đã lập, hoàn thành, trễ hạn để điều phối công việc.",
    icon: ClipboardCheckIcon,
    access: ACCESS.household,
    available: true,
  },
  {
    type: "Supply" as const,
    to: "/reports/supplies",
    description: "Xuất nhập tồn vật tư trong kỳ và đối chiếu xuất kho với công việc.",
    icon: PackageIcon,
    access: ACCESS.stockManager,
    available: true,
  },
  {
    type: "Finance" as const,
    to: "/reports/finance",
    description: "Chi phí, doanh thu, lợi nhuận theo mùa vụ, cơ cấu chi phí và dòng tiền.",
    icon: WalletIcon,
    access: ACCESS.financeManager,
    available: true,
  },
];

/**
 * `/reports`: trang danh sách các báo cáo (FR-RPT-02). Báo cáo Thành viên hộ chỉ thiếu quyền bổ sung thì hiện mờ kèm lý do,
 * báo cáo bị chặn vì vai trò thì ẩn.
 */
export function ReportListPage() {
  const { data: user } = useCurrentUser();
  if (!user) {
    return null;
  }

  const allowedReports = shownTo(reportCards, user);

  return (
    <div className="flex flex-col gap-4">
      <PageHeader
        title="Báo cáo"
        description="Tổng hợp số liệu sản xuất, công việc, kho vật tư và tài chính theo bộ lọc thời gian."
        backTo="/more"
      />

      {allowedReports.length === 0 ? (
        <EmptyState message="Tài khoản hiện không có quyền xem báo cáo nào." />
      ) : (
        <ul className="grid grid-cols-1 gap-3 md:grid-cols-2">
          {allowedReports.map((report) => {
            const cardContent = (
              <>
                <div className="flex size-10 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
                  <report.icon className="size-5" aria-hidden />
                </div>
                <div className="min-w-0 flex-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <h2 className="font-semibold">{reportTypeLabels[report.type]}</h2>
                    {!report.available && <Badge variant="secondary">Sắp có</Badge>}
                  </div>
                  <p className="mt-0.5 text-sm text-muted-foreground">{report.description}</p>
                  {report.missingPermission && <PermissionHint permission={report.missingPermission} className="mt-1" />}
                </div>
                {report.available && !report.missingPermission && (
                  <ChevronRightIcon className="size-5 shrink-0 text-muted-foreground" aria-hidden />
                )}
              </>
            );

            return (
              <li key={report.to}>
                {report.available && !report.missingPermission ? (
                  <Link
                    to={report.to}
                    className="flex min-h-16 items-center gap-3 rounded-lg border bg-card p-4 transition-colors hover:bg-muted/50"
                  >
                    {cardContent}
                  </Link>
                ) : (
                  <div
                    aria-disabled="true"
                    className="flex min-h-16 items-center gap-3 rounded-lg border bg-card/60 p-4 opacity-75"
                  >
                    {cardContent}
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}
