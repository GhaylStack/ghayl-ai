using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhaylAI.Migrations.PostgreSQL.Automation;

/// <inheritdoc />
public partial class InitialAutomation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "automation");

        migrationBuilder.CreateTable(
            name: "Connectors",
            schema: "automation",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                SourceId = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                CollectionId = table.Column<Guid>(type: "uuid", nullable: false),
                Revision = table.Column<int>(type: "integer", nullable: false),
                LastSyncedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LastStatus = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Connectors", x => x.Id);
                table.UniqueConstraint("AK_Connectors_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "Workflows",
            schema: "automation",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                Revision = table.Column<int>(type: "integer", nullable: false),
                StepsJson = table.Column<string>(type: "text", nullable: false),
                UpdatedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Workflows", x => x.Id);
                table.UniqueConstraint("AK_Workflows_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "ConnectorFiles",
            schema: "automation",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                ConnectorId = table.Column<Guid>(type: "uuid", nullable: false),
                RelativePath = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                DocumentVersion = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ConnectorFiles", x => x.Id);
                table.ForeignKey(
                    name: "FK_ConnectorFiles_Connectors_TenantId_ConnectorId",
                    columns: x => new { x.TenantId, x.ConnectorId },
                    principalSchema: "automation",
                    principalTable: "Connectors",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Syncs",
            schema: "automation",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                ConnectorId = table.Column<Guid>(type: "uuid", nullable: false),
                Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                StartedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CompletedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Imported = table.Column<int>(type: "integer", nullable: false),
                Updated = table.Column<int>(type: "integer", nullable: false),
                Unchanged = table.Column<int>(type: "integer", nullable: false),
                Missing = table.Column<int>(type: "integer", nullable: false),
                ErrorCode = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                FailedRelativePath = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Syncs", x => x.Id);
                table.ForeignKey(
                    name: "FK_Syncs_Connectors_TenantId_ConnectorId",
                    columns: x => new { x.TenantId, x.ConnectorId },
                    principalSchema: "automation",
                    principalTable: "Connectors",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Runs",
            schema: "automation",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                WorkflowId = table.Column<Guid>(type: "uuid", nullable: false),
                WorkflowName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                WorkflowRevision = table.Column<int>(type: "integer", nullable: false),
                Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                ResultsJson = table.Column<string>(type: "text", nullable: false),
                StartedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                CompletedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Runs", x => x.Id);
                table.ForeignKey(
                    name: "FK_Runs_Workflows_TenantId_WorkflowId",
                    columns: x => new { x.TenantId, x.WorkflowId },
                    principalSchema: "automation",
                    principalTable: "Workflows",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ConnectorFiles_TenantId_ConnectorId_RelativePath",
            schema: "automation",
            table: "ConnectorFiles",
            columns: new[] { "TenantId", "ConnectorId", "RelativePath" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Connectors_TenantId_SourceId_CollectionId",
            schema: "automation",
            table: "Connectors",
            columns: new[] { "TenantId", "SourceId", "CollectionId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Runs_TenantId_OwnerId_WorkflowId",
            schema: "automation",
            table: "Runs",
            columns: new[] { "TenantId", "OwnerId", "WorkflowId" });

        migrationBuilder.CreateIndex(
            name: "IX_Runs_TenantId_WorkflowId",
            schema: "automation",
            table: "Runs",
            columns: new[] { "TenantId", "WorkflowId" });

        migrationBuilder.CreateIndex(
            name: "IX_Syncs_TenantId_ConnectorId",
            schema: "automation",
            table: "Syncs",
            columns: new[] { "TenantId", "ConnectorId" });

        migrationBuilder.CreateIndex(
            name: "IX_Workflows_TenantId_OwnerId",
            schema: "automation",
            table: "Workflows",
            columns: new[] { "TenantId", "OwnerId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ConnectorFiles",
            schema: "automation");

        migrationBuilder.DropTable(
            name: "Runs",
            schema: "automation");

        migrationBuilder.DropTable(
            name: "Syncs",
            schema: "automation");

        migrationBuilder.DropTable(
            name: "Workflows",
            schema: "automation");

        migrationBuilder.DropTable(
            name: "Connectors",
            schema: "automation");
    }
}
