import { Loader2Icon, PlusIcon, Trash2Icon, UserPlusIcon } from "lucide-react";
import { useState } from "react";
import { Link, useParams } from "react-router";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { DateText } from "@/components/common/DateText";
import { EmptyState } from "@/components/common/EmptyState";
import { ErrorAlert } from "@/components/common/ErrorAlert";
import { LoadingState } from "@/components/common/LoadingState";
import { PageHeader } from "@/components/common/PageHeader";
import { showError, showSuccess } from "@/components/common/toast";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  useAssignSeason,
  useHouseholdMembers,
  useSeasonAssignments,
  useSeasonDetail,
  useUnassignSeason,
} from "@/features/seasons/queries";
import type { SeasonAssignmentItem } from "@/features/seasons/types";
import { type ConfirmationItem, getConfirmationItems } from "@/lib/api-error";
import { userRoleLabels } from "@/lib/enum-labels";
import { formatSeasonName } from "@/lib/format";

export function SeasonMembersPage() {
  const { id = "" } = useParams();
  const { data: season, isLoading: isSeasonLoading } = useSeasonDetail(id);
  const { data: assignments, isLoading: isAssignmentsLoading, error } = useSeasonAssignments(id);
  const { data: members, isLoading: isMembersLoading } = useHouseholdMembers();

  const assignMutation = useAssignSeason(id);
  const unassignMutation = useUnassignSeason(id);

  // Modal thêm nhiều người một lần (H14)
  const [addModalOpen, setAddModalOpen] = useState(false);
  const [selectedUserIds, setSelectedUserIds] = useState<string[]>([]);
  const [assigningBatch, setAssigningBatch] = useState(false);

  // Modal xác nhận thu hồi phân công (BR-GEN-14, BR-USR-12)
  const [confirmUnassignOpen, setConfirmUnassignOpen] = useState(false);
  const [unassignTarget, setUnassignTarget] = useState<SeasonAssignmentItem | null>(null);
  const [confirmItems, setConfirmItems] = useState<ConfirmationItem[]>([]);
  const [confirmDescription, setConfirmDescription] = useState<string>("");

  if (isSeasonLoading || isAssignmentsLoading) {
    return <LoadingState variant="list" />;
  }

  if (error || !season) {
    return (
      <div className="space-y-4 p-4">
        <PageHeader title="Phân công thành viên" backTo={`/seasons/${id}`} />
        <ErrorAlert error={error ?? new Error("Không tìm thấy mùa vụ")} />
      </div>
    );
  }

  // Danh sách người khả dụng để phân công: không phải Owner, chưa bị khóa, chưa được phân công
  const assignedUserIds = new Set(assignments?.map((a) => a.userId) ?? []);
  const availableMembers = (members ?? []).filter(
    (m) => m.role !== "Owner" && !m.isLocked && !assignedUserIds.has(m.id),
  );

  function toggleMemberSelection(userId: string) {
    setSelectedUserIds((prev) =>
      prev.includes(userId) ? prev.filter((item) => item !== userId) : [...prev, userId],
    );
  }

  function handleOpenAddModal(open: boolean) {
    setAddModalOpen(open);
    if (!open) {
      setSelectedUserIds([]);
    }
  }

  const handleAssign = async () => {
    if (selectedUserIds.length === 0) return;
    setAssigningBatch(true);
    let succeededCount = 0;
    let firstError: unknown = null;
    const failedIds: string[] = [];

    for (const userId of selectedUserIds) {
      try {
        await assignMutation.mutateAsync({ seasonId: id, userId });
        succeededCount += 1;
      } catch (err) {
        if (!firstError) {
          firstError = err;
        }
        failedIds.push(userId);
      }
    }

    setAssigningBatch(false);

    if (succeededCount > 0) {
      showSuccess(
        succeededCount === 1
          ? "Đã phân công người vào mùa vụ."
          : `Đã phân công ${succeededCount} người vào mùa vụ.`,
      );
    }

    if (firstError) {
      showError(firstError);
      setSelectedUserIds(failedIds);
    } else {
      setAddModalOpen(false);
      setSelectedUserIds([]);
    }
  };

  const handleStartUnassign = async (assignment: SeasonAssignmentItem) => {
    setUnassignTarget(assignment);
    try {
      await unassignMutation.mutateAsync({
        id: assignment.id,
        request: { confirmed: false },
      });
      showSuccess(`Đã thu hồi phân công của ${assignment.fullName}.`);
      setUnassignTarget(null);
    } catch (err: unknown) {
      const items = getConfirmationItems(err);
      if (items.length > 0) {
        setConfirmItems(items);
        setConfirmDescription(
          `${assignment.fullName} còn công việc chưa hoàn thành trong mùa vụ. Sau khi xác nhận, các công việc này sẽ được chuyển về trạng thái chưa giao người.`,
        );
        setConfirmUnassignOpen(true);
      } else {
        showError(err);
        setUnassignTarget(null);
      }
    }
  };

  const handleConfirmUnassign = async () => {
    if (!unassignTarget) return;
    try {
      await unassignMutation.mutateAsync({
        id: unassignTarget.id,
        request: { confirmed: true },
      });
      setConfirmUnassignOpen(false);
      setUnassignTarget(null);
      setConfirmItems([]);
      showSuccess(`Đã thu hồi phân công của ${unassignTarget.fullName}.`);
    } catch (err) {
      showError(err);
    }
  };

  return (
    <div className="space-y-4 pb-12">
      <PageHeader
        title="Phân công thành viên"
        description={formatSeasonName(season)}
        backTo={`/seasons/${id}`}
        action={
          <Button size="sm" onClick={() => setAddModalOpen(true)}>
            <UserPlusIcon className="mr-1.5 h-4 w-4" /> Thêm người
          </Button>
        }
      />

      {/* Danh sách phân công */}
      {!assignments || assignments.length === 0 ? (
        <EmptyState
          message="Chưa có người được phân công. Chủ hộ phân công Thành viên hộ hoặc Nhân công để họ có thể xem và thực hiện công việc của mùa vụ này."
          action={
            <Button onClick={() => setAddModalOpen(true)}>
              <PlusIcon className="mr-1.5 h-4 w-4" /> Phân công ngay
            </Button>
          }
        />
      ) : (
        <div className="space-y-2">
          {assignments.map((assignment) => (
            <div
              key={assignment.id}
              className="flex items-center justify-between rounded-lg border bg-card p-3.5"
            >
              <div className="min-w-0 space-y-0.5">
                <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
                  {assignment.userCode && <span className="block font-mono text-xs break-all text-muted-foreground">{assignment.userCode}</span>}
                  <span className="text-sm font-semibold wrap-anywhere">{assignment.fullName}</span>
                  <span className="rounded-full bg-secondary px-2 py-0.5 text-[10px] font-medium">
                    {userRoleLabels[assignment.role]}
                  </span>
                </div>
                <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5 text-xs text-muted-foreground">
                  {assignment.phoneNumber && <span>{assignment.phoneNumber}</span>}
                  {assignment.phoneNumber && <span>·</span>}
                  <span>
                    Phân công: <DateText value={assignment.createdAt} withTime />
                  </span>
                </div>
              </div>
              <Button
                variant="ghost"
                size="icon"
                className="text-muted-foreground hover:text-destructive"
                onClick={() => handleStartUnassign(assignment)}
                disabled={unassignMutation.isPending}
              >
                <Trash2Icon className="h-4 w-4" />
                <span className="sr-only">Thu hồi</span>
              </Button>
            </div>
          ))}
        </div>
      )}

      {/* Modal Thêm nhiều người vào mùa vụ (H14) */}
      <Dialog open={addModalOpen} onOpenChange={handleOpenAddModal}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Thêm người vào mùa vụ</DialogTitle>
            <DialogDescription>
              Chọn một hoặc nhiều Thành viên hộ, Nhân công để cấp quyền làm việc trong mùa vụ này.
            </DialogDescription>
          </DialogHeader>

          {isMembersLoading ? (
            <div className="py-4 text-center text-sm text-muted-foreground">
              Đang tải danh sách thành viên...
            </div>
          ) : availableMembers.length === 0 ? (
            <div className="py-4 text-center space-y-2 text-sm text-muted-foreground">
              <p>Không có thành viên hoặc nhân công nào khả dụng để phân công.</p>
              <Button variant="link" size="sm" asChild>
                <Link to="/members/new">Tạo tài khoản thành viên mới ›</Link>
              </Button>
            </div>
          ) : (
            <div className="max-h-72 space-y-2 overflow-y-auto py-2">
              {availableMembers.map((m) => {
                const checked = selectedUserIds.includes(m.id);
                return (
                  <label
                    key={m.id}
                    className="flex min-h-11 cursor-pointer items-center gap-3 rounded-md border p-2.5 text-sm hover:bg-muted/50"
                  >
                    <input
                      type="checkbox"
                      checked={checked}
                      onChange={() => toggleMemberSelection(m.id)}
                      disabled={assigningBatch}
                      className="h-4 w-4 accent-primary"
                    />
                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5">
                        {m.code && <span className="block font-mono text-xs break-all text-muted-foreground">{m.code}</span>}
                        <span className="font-medium wrap-anywhere">{m.fullName}</span>
                        <span className="shrink-0 rounded-full bg-secondary px-2 py-0.5 text-[10px] font-medium">
                          {userRoleLabels[m.role]}
                        </span>
                      </div>
                      {m.phoneNumber && <div className="text-xs text-muted-foreground">{m.phoneNumber}</div>}
                    </div>
                  </label>
                );
              })}
            </div>
          )}

          <DialogFooter>
            <Button
              variant="outline"
              onClick={() => handleOpenAddModal(false)}
              disabled={assigningBatch}
            >
              Quay lại
            </Button>
            <Button
              onClick={() => void handleAssign()}
              disabled={selectedUserIds.length === 0 || assigningBatch}
            >
              {assigningBatch && <Loader2Icon className="mr-2 h-4 w-4 animate-spin" />}
              {selectedUserIds.length > 0 ? `Phân công (${selectedUserIds.length})` : "Phân công"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Dialog xác nhận 2 bước khi có việc chưa làm (BR-GEN-14, BR-USR-12) */}
      <ConfirmDialog
        open={confirmUnassignOpen}
        onOpenChange={setConfirmUnassignOpen}
        title="Thu hồi phân công?"
        description={confirmDescription}
        items={confirmItems}
        confirmLabel="Thu hồi phân công"
        onConfirm={handleConfirmUnassign}
        pending={unassignMutation.isPending}
        destructive
      />
    </div>
  );
}
