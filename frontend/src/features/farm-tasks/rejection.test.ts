import { describe, expect, it } from "vitest";
import { canRejectFarmTask } from "@/features/farm-tasks/rejection";
import { rejectFarmTaskSchema } from "@/features/farm-tasks/schemas";

const assignment = {
  id: "assignment",
  status: "Pending",
  assignedById: "owner",
  assignedByName: "Chủ hộ",
  acceptedAt: null,
} as const;
const task = { assigneeId: "a", status: "Pending", currentAssignment: assignment } as const;

describe("Từ chối việc", () => {
  it("bắt buộc lý do sau khi bỏ khoảng trắng", () => {
    expect(rejectFarmTaskSchema.safeParse({ reason: "  " }).success).toBe(false);
    expect(rejectFarmTaskSchema.parse({ reason: "  Bận  " }).reason).toBe("Bận");
  });

  it.each(["Member", "Worker"] as const)("cho %s từ chối trước và sau khi nhận", (role) => {
    const user = { id: "a", role };
    expect(canRejectFarmTask(task, user)).toBe(true);
    expect(canRejectFarmTask({
      ...task, status: "WaitingForSupply", currentAssignment: { ...assignment, status: "Accepted" },
    }, user)).toBe(true);
    expect(canRejectFarmTask({ ...task, status: "Done" }, user)).toBe(false);
    expect(canRejectFarmTask({ ...task, currentAssignment: null }, user)).toBe(false);
    expect(canRejectFarmTask({ ...task, assigneeId: "b" }, user)).toBe(false);
  });

  it("Chủ hộ không có thao tác từ chối", () => {
    expect(canRejectFarmTask(task, { id: "a", role: "Owner" })).toBe(false);
  });
});
