using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhaylAI.Migrations.PostgreSQL.Knowledge;

public partial class KnowledgeSourceReviews : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SourceReviews", schema: "knowledge",
            columns: table => new
            {
                TenantId = table.Column<string>(type: "text", nullable: false),
                DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                Version = table.Column<int>(type: "integer", nullable: false),
                ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                SubmittedBy = table.Column<Guid>(type: "uuid", nullable: false),
                SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                WithdrawnBy = table.Column<Guid>(type: "uuid", nullable: true),
                WithdrawnAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SourceReviews", row => new { row.TenantId, row.DocumentId, row.Version });
                table.ForeignKey("FK_SourceReviews_Documents_TenantId_DocumentId",
                    row => new { row.TenantId, row.DocumentId }, "Documents", principalSchema: "knowledge",
                    principalColumns: new[] { "TenantId", "Id" }, onDelete: ReferentialAction.Cascade);
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "SourceReviews", schema: "knowledge");
}
