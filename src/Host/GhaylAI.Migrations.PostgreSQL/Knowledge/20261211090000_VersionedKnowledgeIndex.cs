using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhaylAI.Migrations.PostgreSQL.Knowledge;

/// <inheritdoc />
public partial class VersionedKnowledgeIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddUniqueConstraint(
            name: "AK_Chunks_TenantId_Id",
            schema: "knowledge",
            table: "Chunks",
            columns: new[] { "TenantId", "Id" });

        migrationBuilder.CreateTable(
            name: "IndexGenerations",
            schema: "knowledge",
            columns: table => new
            {
                TenantId = table.Column<string>(type: "text", nullable: false),
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Identity = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                ArtifactSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Dimensions = table.Column<int>(type: "integer", nullable: false),
                CreatedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Published = table.Column<bool>(type: "boolean", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_IndexGenerations", row => new { row.TenantId, row.Id }));

        migrationBuilder.CreateTable(
            name: "IndexHeads",
            schema: "knowledge",
            columns: table => new
            {
                TenantId = table.Column<string>(type: "text", nullable: false),
                GenerationId = table.Column<Guid>(type: "uuid", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IndexHeads", row => row.TenantId);
                table.ForeignKey("FK_IndexHeads_IndexGenerations_TenantId_GenerationId",
                    row => new { row.TenantId, row.GenerationId }, "IndexGenerations",
                    principalSchema: "knowledge", principalColumns: new[] { "TenantId", "Id" }, onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "IndexPassages",
            schema: "knowledge",
            columns: table => new
            {
                TenantId = table.Column<string>(type: "text", nullable: false),
                GenerationId = table.Column<Guid>(type: "uuid", nullable: false),
                ChunkId = table.Column<Guid>(type: "uuid", nullable: false),
                Vectors = table.Column<byte[]>(type: "bytea", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IndexPassages", row => new { row.TenantId, row.GenerationId, row.ChunkId });
                table.ForeignKey("FK_IndexPassages_Chunks_TenantId_ChunkId",
                    row => new { row.TenantId, row.ChunkId }, "Chunks",
                    principalSchema: "knowledge", principalColumns: new[] { "TenantId", "Id" }, onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_IndexPassages_IndexGenerations_TenantId_GenerationId",
                    row => new { row.TenantId, row.GenerationId }, "IndexGenerations",
                    principalSchema: "knowledge", principalColumns: new[] { "TenantId", "Id" }, onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_IndexHeads_TenantId_GenerationId", schema: "knowledge", table: "IndexHeads",
            columns: new[] { "TenantId", "GenerationId" });
        migrationBuilder.CreateIndex(
            name: "IX_IndexPassages_TenantId_ChunkId", schema: "knowledge", table: "IndexPassages",
            columns: new[] { "TenantId", "ChunkId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "IndexHeads", schema: "knowledge");
        migrationBuilder.DropTable(name: "IndexPassages", schema: "knowledge");
        migrationBuilder.DropTable(name: "IndexGenerations", schema: "knowledge");
        migrationBuilder.DropUniqueConstraint(name: "AK_Chunks_TenantId_Id", schema: "knowledge", table: "Chunks");
    }
}