using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhaylAI.Migrations.PostgreSQL.Identity
{
    /// <inheritdoc />
    public partial class MobileSessionDevice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProtectedDeviceToken",
                schema: "identity",
                table: "UserSessions",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProtectedDeviceToken",
                schema: "identity",
                table: "UserSessions");
        }
    }
}
