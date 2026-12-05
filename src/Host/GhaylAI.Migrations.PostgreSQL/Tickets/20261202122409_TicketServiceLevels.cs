using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhaylAI.Migrations.PostgreSQL.Tickets
{
    /// <inheritdoc />
    public partial class TicketServiceLevels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                schema: "tickets",
                table: "Tickets",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SlaPolicyId",
                schema: "tickets",
                table: "Tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SlaUnitId",
                schema: "tickets",
                table: "Tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SlaVersion",
                schema: "tickets",
                table: "Tickets",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SlaHistory",
                schema: "tickets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "text", nullable: false),
                    TicketId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    Target = table.Column<string>(type: "text", nullable: true),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SlaHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SlaHistory_Tickets_TicketId",
                        column: x => x.TicketId,
                        principalSchema: "tickets",
                        principalTable: "Tickets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SlaPolicies",
                schema: "tickets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "text", nullable: false),
                    Category = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Priority = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Current = table.Column<bool>(type: "boolean", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    FirstResponseMinutes = table.Column<int>(type: "integer", nullable: false),
                    ResolutionMinutes = table.Column<int>(type: "integer", nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Escalate = table.Column<bool>(type: "boolean", nullable: false),
                    FallbackUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChangedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SlaPolicies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SlaTargets",
                schema: "tickets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "text", nullable: false),
                    TicketId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    DueAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ActualAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    BreachedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NextCheckAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Escalation = table.Column<string>(type: "text", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SlaTargets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SlaTargets_Tickets_TicketId",
                        column: x => x.TicketId,
                        principalSchema: "tickets",
                        principalTable: "Tickets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_SlaPolicyId",
                schema: "tickets",
                table: "Tickets",
                column: "SlaPolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_SlaUnitId",
                schema: "tickets",
                table: "Tickets",
                column: "SlaUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_SlaHistory_TenantId_TicketId_AtUtc",
                schema: "tickets",
                table: "SlaHistory",
                columns: new[] { "TenantId", "TicketId", "AtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SlaHistory_TicketId",
                schema: "tickets",
                table: "SlaHistory",
                column: "TicketId");

            migrationBuilder.CreateIndex(
                name: "IX_SlaPolicies_TenantId_Category_Priority",
                schema: "tickets",
                table: "SlaPolicies",
                columns: new[] { "TenantId", "Category", "Priority" },
                unique: true,
                filter: "\"Current\"");

            migrationBuilder.CreateIndex(
                name: "IX_SlaPolicies_TenantId_Category_Priority_Version",
                schema: "tickets",
                table: "SlaPolicies",
                columns: new[] { "TenantId", "Category", "Priority", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SlaTargets_TenantId_NextCheckAtUtc",
                schema: "tickets",
                table: "SlaTargets",
                columns: new[] { "TenantId", "NextCheckAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SlaTargets_TenantId_TicketId_Kind",
                schema: "tickets",
                table: "SlaTargets",
                columns: new[] { "TenantId", "TicketId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SlaTargets_TicketId",
                schema: "tickets",
                table: "SlaTargets",
                column: "TicketId");

            migrationBuilder.AddForeignKey(
                name: "FK_Tickets_SlaPolicies_SlaPolicyId",
                schema: "tickets",
                table: "Tickets",
                column: "SlaPolicyId",
                principalSchema: "tickets",
                principalTable: "SlaPolicies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Tickets_SlaPolicies_SlaPolicyId",
                schema: "tickets",
                table: "Tickets");

            migrationBuilder.DropTable(
                name: "SlaHistory",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "SlaPolicies",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "SlaTargets",
                schema: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_Tickets_SlaPolicyId",
                schema: "tickets",
                table: "Tickets");

            migrationBuilder.DropIndex(
                name: "IX_Tickets_SlaUnitId",
                schema: "tickets",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "Category",
                schema: "tickets",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "SlaPolicyId",
                schema: "tickets",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "SlaUnitId",
                schema: "tickets",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "SlaVersion",
                schema: "tickets",
                table: "Tickets");
        }
    }
}
