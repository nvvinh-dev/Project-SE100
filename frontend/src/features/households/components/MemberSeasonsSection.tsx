import { DataList } from "@/components/common/DataList";
import { DateText } from "@/components/common/DateText";
import { EmptyState } from "@/components/common/EmptyState";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { LoadingState } from "@/components/common/LoadingState";
import { StatusBadge } from "@/components/common/StatusBadge";
import { useMemberSeasonAssignments } from "@/features/households/queries";
import type { MemberSeasonAssignmentItem } from "@/features/households/types";
import { formatSeasonName } from "@/lib/format";

/**
 * Khối chỉ đọc "Mùa vụ được phân công" ở chi tiết thành viên (FR-HH-11): các mùa vụ `Planned`, `InProgress`
 * mà thành viên đang được phân công; chạm một mùa vụ để mở. Phân công, thu hồi làm ở trang mùa vụ.
 */
export function MemberSeasonsSection({ memberId }: { memberId: string }) {
  const assignments = useMemberSeasonAssignments(memberId);

  return (
    <section className="flex flex-col gap-3" aria-labelledby="member-seasons-heading">
      <h2 id="member-seasons-heading" className="font-semibold">
        Mùa vụ được phân công
      </h2>

      {assignments.isPending ? (
        <LoadingState variant="list" />
      ) : assignments.isError ? (
        <ErrorAlert error={assignments.error} onRetry={() => void assignments.refetch()} />
      ) : assignments.data.length === 0 ? (
        <EmptyState message="Chưa được phân công mùa vụ nào." />
      ) : (
        <DataList
          items={assignments.data}
          getKey={(item) => item.id}
          getCode={(item) => item.seasonCode}
          getHref={(item) => `/seasons/${item.seasonId}`}
          title={(item) => formatSeasonName(item)}
          subtitle={(item) => <SeasonDates item={item} />}
          badge={(item) => <StatusBadge kind="SeasonStatus" value={item.status} />}
          columns={[
            { header: "Mùa vụ", cell: (item) => formatSeasonName(item) },
            { header: "Thời gian", cell: (item) => <SeasonDates item={item} /> },
            { header: "Trạng thái", cell: (item) => <StatusBadge kind="SeasonStatus" value={item.status} /> },
          ]}
        />
      )}
    </section>
  );
}

function SeasonDates({ item }: { item: MemberSeasonAssignmentItem }) {
  return (
    <span>
      <DateText value={item.startDate} /> → <DateText value={item.expectedHarvestDate} />
    </span>
  );
}
