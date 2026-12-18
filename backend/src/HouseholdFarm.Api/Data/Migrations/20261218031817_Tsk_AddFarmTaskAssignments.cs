using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HouseholdFarm.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Tsk_AddFarmTaskAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "farm_task_assignments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    farm_task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assignee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assigned_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    accepted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    rejected_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reject_reason = table.Column<string>(type: "text", nullable: true),
                    closed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_farm_task_assignments", x => x.id);
                    table.CheckConstraint("ck_farm_task_assignments_rejected", "(status = 'Rejected') = (rejected_at IS NOT NULL) AND (rejected_at IS NULL OR reject_reason IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_farm_task_assignments_asp_net_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_farm_task_assignments_asp_net_users_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_farm_task_assignments_farm_tasks_farm_task_id",
                        column: x => x.farm_task_id,
                        principalTable: "farm_tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_farm_task_assignments_households_household_id",
                        column: x => x.household_id,
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_farm_task_assignments_users_assigned_by_id",
                        column: x => x.assigned_by_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_farm_task_assignments_users_assignee_id",
                        column: x => x.assignee_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "farm_task_assignment_photos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    object_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    content_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    size_bytes = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_farm_task_assignment_photos", x => x.id);
                    table.CheckConstraint("ck_farm_task_assignment_photos_size_bytes", "size_bytes > 0");
                    table.ForeignKey(
                        name: "fk_farm_task_assignment_photos_asp_net_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "asp_net_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_farm_task_assignment_photos_farm_task_assignments_assignmen",
                        column: x => x.assignment_id,
                        principalTable: "farm_task_assignments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_farm_task_assignment_photos_households_household_id",
                        column: x => x.household_id,
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignment_photos_assignment_id",
                table: "farm_task_assignment_photos",
                column: "assignment_id");

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignment_photos_created_by_id",
                table: "farm_task_assignment_photos",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignment_photos_household_id",
                table: "farm_task_assignment_photos",
                column: "household_id");

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignment_photos_object_key",
                table: "farm_task_assignment_photos",
                column: "object_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignments_assigned_by_id",
                table: "farm_task_assignments",
                column: "assigned_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignments_assignee_id",
                table: "farm_task_assignments",
                column: "assignee_id");

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignments_created_by_id",
                table: "farm_task_assignments",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignments_farm_task_id_created_at",
                table: "farm_task_assignments",
                columns: new[] { "farm_task_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignments_farm_task_id_open",
                table: "farm_task_assignments",
                column: "farm_task_id",
                unique: true,
                filter: "status IN ('Pending', 'Accepted')");

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignments_household_id",
                table: "farm_task_assignments",
                column: "household_id");

            migrationBuilder.CreateIndex(
                name: "ix_farm_task_assignments_updated_by_id",
                table: "farm_task_assignments",
                column: "updated_by_id");

            // Việc đang giao trước khi có bước nhận việc được coi là đã nhận: không tạo lịch sử chờ nhận giả, người đang làm không bị chặn.
            // Người giao là người tạo việc; việc Done, Cancelled không có lần giao.
            migrationBuilder.Sql(
                """
                INSERT INTO farm_task_assignments
                    (id, household_id, farm_task_id, assignee_id, assigned_by_id, status, accepted_at, created_at, created_by_id)
                SELECT gen_random_uuid(), t.household_id, t.id, t.assignee_id, t.created_by_id, 'Accepted', now(), now(), t.created_by_id
                FROM farm_tasks t
                WHERE t.assignee_id IS NOT NULL
                  AND t.status IN ('Pending', 'WaitingForSupply');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "farm_task_assignment_photos");

            migrationBuilder.DropTable(
                name: "farm_task_assignments");
        }
    }
}
