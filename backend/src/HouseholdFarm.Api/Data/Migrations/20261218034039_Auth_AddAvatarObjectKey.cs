using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HouseholdFarm.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Auth_AddAvatarObjectKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "avatar_object_key",
                table: "asp_net_users",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "avatar_object_key",
                table: "asp_net_users");
        }
    }
}
