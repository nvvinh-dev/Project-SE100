using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HouseholdFarm.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Common_AddLookupCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_seasons_household_id",
                table: "seasons");

            migrationBuilder.DropIndex(
                name: "ix_farm_tasks_household_id",
                table: "farm_tasks");

            migrationBuilder.DropIndex(
                name: "ix_customers_household_id",
                table: "customers");

            migrationBuilder.DropIndex(
                name: "ix_asp_net_users_household_id",
                table: "asp_net_users");

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "stock_transactions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "seasons",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "sales",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "payments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "harvest_records",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "farm_tasks",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "expenses",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "customers",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "crops",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "asp_net_users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lookup_code_counters",
                columns: table => new
                {
                    household_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prefix = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    date_key = table.Column<DateOnly>(type: "date", nullable: false),
                    last_number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lookup_code_counters", x => new { x.household_id, x.prefix, x.date_key });
                    table.CheckConstraint("ck_lookup_code_counters_last_number", "last_number > 0");
                    table.ForeignKey(
                        name: "fk_lookup_code_counters_households_household_id",
                        column: x => x.household_id,
                        principalTable: "households",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Hộ mới và tài khoản đầu tiên có mã (dữ liệu mẫu, tạo hộ kèm thành viên) có thể nằm trong cùng một lần lưu:
            // bộ cấp mã ghi dòng đếm trước khi EF ghi dòng hộ, nên khóa ngoại kiểm tra lúc commit thay vì ngay từng câu lệnh.
            migrationBuilder.Sql(
                "ALTER TABLE lookup_code_counters ALTER CONSTRAINT fk_lookup_code_counters_households_household_id DEFERRABLE INITIALLY DEFERRED;");

            // Cấp bù mã tra cứu cho dữ liệu cũ (BR-GEN-15): theo created_at rồi id, chia nhóm theo hộ, tiền tố, ngày tạo giờ Việt Nam.
            // Cột created_at bắt buộc ở mọi bảng này nên bản ghi nào cũng có ngày. Chạy trước khi đặt NOT NULL và tạo chỉ mục duy nhất.
            migrationBuilder.Sql(BackfillSql("crops", "'CT'"));
            migrationBuilder.Sql(BackfillSql("seasons", "'MV'"));
            migrationBuilder.Sql(BackfillSql("farm_tasks", "'CV'"));
            migrationBuilder.Sql(BackfillSql("harvest_records", "'TH'"));
            migrationBuilder.Sql(BackfillSql(
                "stock_transactions",
                "CASE type WHEN 'In' THEN 'NK' WHEN 'Out' THEN 'XK' WHEN 'Adjustment' THEN 'DC' END"));
            migrationBuilder.Sql(BackfillSql("sales", "'BH'"));
            migrationBuilder.Sql(BackfillSql("payments", "'TT'"));
            migrationBuilder.Sql(BackfillSql("expenses", "'CP'"));
            migrationBuilder.Sql(BackfillSql("customers", "'KH'"));
            // Chỉ Thành viên hộ, Nhân công có mã TV; Chủ hộ, Quản trị hệ thống giữ trống.
            migrationBuilder.Sql(BackfillSql("asp_net_users", "'TV'", "role IN ('Member', 'Worker')"));

            migrationBuilder.AlterColumn<string>(
                name: "code",
                table: "stock_transactions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                table: "seasons",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                table: "sales",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                table: "payments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                table: "harvest_records",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                table: "farm_tasks",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                table: "expenses",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                table: "customers",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                table: "crops",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_transactions_household_id_code",
                table: "stock_transactions",
                columns: new[] { "household_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_seasons_household_id_code",
                table: "seasons",
                columns: new[] { "household_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sales_household_id_code",
                table: "sales",
                columns: new[] { "household_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_payments_household_id_code",
                table: "payments",
                columns: new[] { "household_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_harvest_records_household_id_code",
                table: "harvest_records",
                columns: new[] { "household_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_farm_tasks_household_id_code",
                table: "farm_tasks",
                columns: new[] { "household_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_expenses_household_id_code",
                table: "expenses",
                columns: new[] { "household_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customers_household_id_code",
                table: "customers",
                columns: new[] { "household_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_crops_household_id_code",
                table: "crops",
                columns: new[] { "household_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_asp_net_users_household_id_code",
                table: "asp_net_users",
                columns: new[] { "household_id", "code" },
                unique: true,
                filter: "code IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lookup_code_counters");

            migrationBuilder.DropIndex(
                name: "ix_stock_transactions_household_id_code",
                table: "stock_transactions");

            migrationBuilder.DropIndex(
                name: "ix_seasons_household_id_code",
                table: "seasons");

            migrationBuilder.DropIndex(
                name: "ix_sales_household_id_code",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "ix_payments_household_id_code",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "ix_harvest_records_household_id_code",
                table: "harvest_records");

            migrationBuilder.DropIndex(
                name: "ix_farm_tasks_household_id_code",
                table: "farm_tasks");

            migrationBuilder.DropIndex(
                name: "ix_expenses_household_id_code",
                table: "expenses");

            migrationBuilder.DropIndex(
                name: "ix_customers_household_id_code",
                table: "customers");

            migrationBuilder.DropIndex(
                name: "ix_crops_household_id_code",
                table: "crops");

            migrationBuilder.DropIndex(
                name: "ix_asp_net_users_household_id_code",
                table: "asp_net_users");

            migrationBuilder.DropColumn(
                name: "code",
                table: "stock_transactions");

            migrationBuilder.DropColumn(
                name: "code",
                table: "seasons");

            migrationBuilder.DropColumn(
                name: "code",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "code",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "code",
                table: "harvest_records");

            migrationBuilder.DropColumn(
                name: "code",
                table: "farm_tasks");

            migrationBuilder.DropColumn(
                name: "code",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "code",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "code",
                table: "crops");

            migrationBuilder.DropColumn(
                name: "code",
                table: "asp_net_users");

            migrationBuilder.CreateIndex(
                name: "ix_seasons_household_id",
                table: "seasons",
                column: "household_id");

            migrationBuilder.CreateIndex(
                name: "ix_farm_tasks_household_id",
                table: "farm_tasks",
                column: "household_id");

            migrationBuilder.CreateIndex(
                name: "ix_customers_household_id",
                table: "customers",
                column: "household_id");

            migrationBuilder.CreateIndex(
                name: "ix_asp_net_users_household_id",
                table: "asp_net_users",
                column: "household_id");
        }
    
    // Mỗi bảng một câu lệnh: đánh số trong từng nhóm (hộ, tiền tố, ngày), nối tiếp số lớn nhất đã có trong bảng đếm, ghi mã cho dòng
    // chưa có mã (dòng đã có mã giữ nguyên), rồi đưa số lớn nhất của nhóm vào bảng đếm để mã cấp sau không trùng.
    private static string BackfillSql(string table, string prefix, string? filter = null) => $"""
        WITH source AS (
            SELECT id, household_id, created_at, {prefix} AS prefix,
                   (created_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS date_key
            FROM {table}
            WHERE code IS NULL{(filter is null ? "" : " AND " + filter)}
        ),
        numbered AS (
            SELECT s.id, s.household_id, s.prefix, s.date_key,
                   COALESCE(c.last_number, 0)
                       + row_number() OVER (PARTITION BY s.household_id, s.prefix, s.date_key ORDER BY s.created_at, s.id) AS number
            FROM source s
            LEFT JOIN lookup_code_counters c
                ON c.household_id = s.household_id AND c.prefix = s.prefix AND c.date_key = s.date_key
        ),
        updated AS (
            UPDATE {table} t
            SET code = n.prefix || to_char(n.date_key, 'DDMMYY') || '-'
                || CASE WHEN n.number < 1000 THEN lpad(n.number::text, 3, '0') ELSE n.number::text END
            FROM numbered n
            WHERE t.id = n.id
            RETURNING n.household_id, n.prefix, n.date_key, n.number
        )
        INSERT INTO lookup_code_counters (household_id, prefix, date_key, last_number)
        SELECT household_id, prefix, date_key, max(number) FROM updated GROUP BY household_id, prefix, date_key
        ON CONFLICT (household_id, prefix, date_key)
        DO UPDATE SET last_number = GREATEST(lookup_code_counters.last_number, EXCLUDED.last_number);
        """;
}
}
