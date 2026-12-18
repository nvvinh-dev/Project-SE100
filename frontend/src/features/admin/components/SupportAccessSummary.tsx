import { InfoIcon } from "lucide-react";
import type { ReactNode } from "react";
import { DateText } from "@/components/common/DateText";
import { StatusBadge } from "@/components/common/StatusBadge";
import { Badge } from "@/components/ui/badge";
import type { HouseholdSupportSummaryResponse } from "@/features/admin/types";
import {
  cropGroupLabels,
  farmTaskStatusLabels,
  soilTypeLabels,
  unitLabels,
  userRoleLabels,
  waterSourceLabels,
} from "@/lib/enum-labels";
import { formatArea, formatPlotName, formatSeasonName } from "@/lib/format";

/**
 * Bản tóm tắt chỉ đọc của một hộ cho truy cập hỗ trợ (FR-ADM-04, BR-USR-16): không có nút sửa, không có số liệu tiền.
 */
export function SupportAccessSummary({ summary }: { summary: HouseholdSupportSummaryResponse }) {
  const { household, members, plots, crops, seasons, farmTaskCounts } = summary;

  return (
    <section aria-labelledby="support-access-title" className="flex flex-col gap-4 rounded-lg border p-4">
      <div className="flex flex-col gap-1">
        <h2 id="support-access-title" className="text-lg font-semibold">
          Truy cập hỗ trợ: {household.name}
        </h2>
        <p className="flex items-start gap-2 text-sm text-muted-foreground">
          <InfoIcon className="mt-0.5 size-4 shrink-0" aria-hidden />
          Chỉ xem. Lần xem này đã được ghi vào nhật ký của hộ, Chủ hộ thấy được kèm lý do.
        </p>
      </div>

      <SummaryBlock title="Thông tin hộ">
        <dl className="grid gap-x-6 gap-y-3 sm:grid-cols-2">
          <InfoRow label="Mã hộ">{household.code}</InfoRow>
          <InfoRow label="Tên hộ">{household.name}</InfoRow>
          <InfoRow label="Địa chỉ sản xuất">{household.productionAddress}</InfoRow>
          <InfoRow label="Thông tin liên hệ">{household.contactInfo ?? "—"}</InfoRow>
          <InfoRow label="Thời điểm tạo hộ">
            <DateText value={household.createdAt} withTime />
          </InfoRow>
        </dl>
      </SummaryBlock>

      <SummaryBlock title={`Thành viên (${members.length})`}>
        <ul className="divide-y">
          {members.map((member) => (
            <li key={member.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
              <span className="min-w-0 break-words">{member.fullName}</span>
              <span className="flex flex-wrap gap-2">
                <Badge variant="secondary">{userRoleLabels[member.role]}</Badge>
                {member.isLocked && <StatusBadge kind="Locked" />}
              </span>
            </li>
          ))}
        </ul>
      </SummaryBlock>

      <SummaryBlock title={`Thửa đất (${plots.length})`} empty={plots.length === 0 ? "Hộ chưa có thửa đất nào." : null}>
        <ul className="divide-y">
          {plots.map((plot) => (
            <li key={plot.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
              <span className="min-w-0 break-words">
                {formatPlotName(plot.code, plot.locationDescription)}
                <span className="block text-sm text-muted-foreground">
                  {formatArea(plot.areaM2)} · {soilTypeLabels[plot.soilType]} · {waterSourceLabels[plot.waterSource]}
                </span>
              </span>
              <StatusBadge kind="RecordStatus" value={plot.status} />
            </li>
          ))}
        </ul>
      </SummaryBlock>

      <SummaryBlock title={`Cây trồng (${crops.length})`} empty={crops.length === 0 ? "Hộ chưa có cây trồng nào." : null}>
        <ul className="divide-y">
          {crops.map((crop) => (
            <li key={crop.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
              <span className="min-w-0 break-words">
                {crop.name}
                <span className="block font-mono text-sm text-muted-foreground">{crop.code}</span>
                <span className="block text-sm text-muted-foreground">
                  {cropGroupLabels[crop.group]} · {unitLabels[crop.yieldUnit]}
                </span>
              </span>
              <StatusBadge kind="RecordStatus" value={crop.status} />
            </li>
          ))}
        </ul>
      </SummaryBlock>

      <SummaryBlock title={`Mùa vụ (${seasons.length})`} empty={seasons.length === 0 ? "Hộ chưa có mùa vụ nào." : null}>
        <ul className="divide-y">
          {seasons.map((season) => (
            <li key={season.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
              <span className="min-w-0 break-words">
                {formatSeasonName(season)}
                <span className="block font-mono text-sm text-muted-foreground">{season.code}</span>
                <span className="block text-sm text-muted-foreground">
                  <DateText value={season.startDate} /> – <DateText value={season.expectedHarvestDate} />
                </span>
              </span>
              <StatusBadge kind="SeasonStatus" value={season.status} />
            </li>
          ))}
        </ul>
      </SummaryBlock>

      <SummaryBlock title="Công việc theo trạng thái">
        <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
          {farmTaskCounts.map((item) => (
            <div key={item.status} className="rounded-md bg-muted/50 p-3">
              <dt className="text-sm text-muted-foreground">{farmTaskStatusLabels[item.status]}</dt>
              <dd className="text-lg font-semibold tabular-nums">{item.count}</dd>
            </div>
          ))}
        </dl>
      </SummaryBlock>
    </section>
  );
}

function SummaryBlock({ title, empty, children }: { title: string; empty?: string | null; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-2">
      <h3 className="font-medium">{title}</h3>
      {empty ? <p className="text-sm text-muted-foreground">{empty}</p> : children}
    </div>
  );
}

function InfoRow({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div>
      <dt className="text-sm text-muted-foreground">{label}</dt>
      <dd className="break-words">{children}</dd>
    </div>
  );
}
