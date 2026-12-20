import { InfoIcon } from "lucide-react";
import type { ReactNode } from "react";
import { DataList } from "@/components/common/DataList";
import { DateText } from "@/components/common/DateText";
import { EmptyState } from "@/components/common/EmptyState";
import { StatTile } from "@/components/common/StatTile";
import { StatusBadge } from "@/components/common/StatusBadge";
import type { HouseholdSupportSummaryResponse } from "@/features/admin/types";
import {
  cropGroupLabels,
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
    <section aria-labelledby="support-access-title" className="flex min-w-0 flex-col gap-5 rounded-lg border p-4">
      <div className="flex flex-col gap-1">
        <h2 id="support-access-title" className="text-lg font-semibold break-words">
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
        <DataList
          items={members}
          getKey={(member) => member.id}
          title={(member) => member.fullName}
          subtitle={(member) => userRoleLabels[member.role]}
          badge={(member) => member.isLocked && <StatusBadge kind="Locked" />}
          columns={[
            { header: "Họ tên", cell: (member) => member.fullName, className: "whitespace-normal wrap-anywhere" },
            { header: "Vai trò", cell: (member) => userRoleLabels[member.role] },
            { header: "Trạng thái", cell: (member) => member.isLocked && <StatusBadge kind="Locked" /> },
          ]}
        />
      </SummaryBlock>

      <SummaryBlock title={`Thửa đất (${plots.length})`} empty={plots.length === 0 ? "Hộ chưa có thửa đất nào." : null}>
        <DataList
          items={plots}
          getKey={(plot) => plot.id}
          title={(plot) => formatPlotName(plot.code, plot.locationDescription)}
          subtitle={(plot) => (
            <>
              {formatArea(plot.areaM2)} · {soilTypeLabels[plot.soilType]} · {waterSourceLabels[plot.waterSource]}
            </>
          )}
          badge={(plot) => <StatusBadge kind="RecordStatus" value={plot.status} />}
          columns={[
            {
              header: "Thửa đất",
              cell: (plot) => formatPlotName(plot.code, plot.locationDescription),
              className: "whitespace-normal wrap-anywhere",
            },
            { header: "Diện tích", cell: (plot) => formatArea(plot.areaM2), className: "text-right" },
            { header: "Loại đất", cell: (plot) => soilTypeLabels[plot.soilType] },
            { header: "Nguồn nước", cell: (plot) => waterSourceLabels[plot.waterSource] },
            { header: "Trạng thái", cell: (plot) => <StatusBadge kind="RecordStatus" value={plot.status} /> },
          ]}
        />
      </SummaryBlock>

      <SummaryBlock title={`Cây trồng (${crops.length})`} empty={crops.length === 0 ? "Hộ chưa có cây trồng nào." : null}>
        <DataList
          items={crops}
          getKey={(crop) => crop.id}
          getCode={(crop) => crop.code}
          title={(crop) => crop.name}
          subtitle={(crop) => (
            <>
              {cropGroupLabels[crop.group]} · {unitLabels[crop.yieldUnit]}
            </>
          )}
          badge={(crop) => <StatusBadge kind="RecordStatus" value={crop.status} />}
          columns={[
            { header: "Tên cây trồng", cell: (crop) => crop.name, className: "whitespace-normal wrap-anywhere" },
            { header: "Nhóm cây trồng", cell: (crop) => cropGroupLabels[crop.group] },
            { header: "Đơn vị sản lượng", cell: (crop) => unitLabels[crop.yieldUnit] },
            { header: "Trạng thái", cell: (crop) => <StatusBadge kind="RecordStatus" value={crop.status} /> },
          ]}
        />
      </SummaryBlock>

      <SummaryBlock title={`Mùa vụ (${seasons.length})`} empty={seasons.length === 0 ? "Hộ chưa có mùa vụ nào." : null}>
        <DataList
          items={seasons}
          getKey={(season) => season.id}
          getCode={(season) => season.code}
          title={formatSeasonName}
          subtitle={(season) => (
            <>
              <DateText value={season.startDate} /> – <DateText value={season.expectedHarvestDate} />
            </>
          )}
          badge={(season) => <StatusBadge kind="SeasonStatus" value={season.status} />}
          columns={[
            { header: "Mùa vụ", cell: formatSeasonName, className: "whitespace-normal wrap-anywhere" },
            { header: "Ngày bắt đầu", cell: (season) => <DateText value={season.startDate} /> },
            { header: "Dự kiến thu hoạch", cell: (season) => <DateText value={season.expectedHarvestDate} /> },
            { header: "Trạng thái", cell: (season) => <StatusBadge kind="SeasonStatus" value={season.status} /> },
          ]}
        />
      </SummaryBlock>

      <SummaryBlock title="Công việc theo trạng thái">
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          {farmTaskCounts.map((item) => (
            <StatTile
              key={item.status}
              label={<StatusBadge kind="FarmTaskStatus" value={item.status} />}
              value={item.count}
              illustration="statTasks"
            />
          ))}
        </div>
      </SummaryBlock>
    </section>
  );
}

function SummaryBlock({ title, empty, children }: { title: string; empty?: string | null; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-2">
      <h3 className="font-medium">{title}</h3>
      {empty ? <EmptyState message={empty} /> : children}
    </div>
  );
}

function InfoRow({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-sm text-muted-foreground">{label}</dt>
      <dd className="break-words">{children}</dd>
    </div>
  );
}
