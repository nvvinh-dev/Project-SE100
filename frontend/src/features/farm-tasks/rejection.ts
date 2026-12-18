import type { FarmTaskDetail } from "@/features/farm-tasks/types";
import type { CurrentUserResponse } from "@/lib/auth/types";

export function canRejectFarmTask(
  task: Pick<FarmTaskDetail, "assigneeId" | "status" | "currentAssignment">,
  user: Pick<CurrentUserResponse, "role" | "id">,
) {
  const assignment = task.currentAssignment;
  return (
    (user.role === "Member" || user.role === "Worker") &&
    task.assigneeId === user.id &&
    (task.status === "Pending" || task.status === "WaitingForSupply") &&
    (assignment?.status === "Pending" || assignment?.status === "Accepted")
  );
}
