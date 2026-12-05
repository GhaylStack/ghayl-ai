using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GhaylAI.Migrations.PostgreSQL.Knowledge;

/// <inheritdoc />
public partial class InitialKnowledge : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "knowledge");

        migrationBuilder.CreateTable(
            name: "Collections",
            schema: "knowledge",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                Visibility = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                Revision = table.Column<int>(type: "integer", nullable: false),
                CreatedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Collections", x => x.Id);
                table.UniqueConstraint("AK_Collections_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "Conversations",
            schema: "knowledge",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                CollectionId = table.Column<Guid>(type: "uuid", nullable: true),
                Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                UpdatedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Conversations", x => x.Id);
                table.UniqueConstraint("AK_Conversations_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "Documents",
            schema: "knowledge",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                CollectionId = table.Column<Guid>(type: "uuid", nullable: false),
                Title = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                FileName = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                ContentType = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                Version = table.Column<int>(type: "integer", nullable: false),
                ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                CreatedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Documents", x => x.Id);
                table.UniqueConstraint("AK_Documents_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_Documents_Collections_TenantId_CollectionId",
                    columns: x => new { x.TenantId, x.CollectionId },
                    principalSchema: "knowledge",
                    principalTable: "Collections",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Members",
            schema: "knowledge",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                CollectionId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Members", x => x.Id);
                table.ForeignKey(
                    name: "FK_Members_Collections_TenantId_CollectionId",
                    columns: x => new { x.TenantId, x.CollectionId },
                    principalSchema: "knowledge",
                    principalTable: "Collections",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Messages",
            schema: "knowledge",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                Question = table.Column<string>(type: "text", nullable: false),
                Answer = table.Column<string>(type: "text", nullable: false),
                Task = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                CitationsJson = table.Column<string>(type: "text", nullable: false),
                EvidenceDependenciesJson = table.Column<string>(type: "text", nullable: false),
                CreatedOnUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Messages", x => x.Id);
                table.ForeignKey(
                    name: "FK_Messages_Conversations_TenantId_ConversationId",
                    columns: x => new { x.TenantId, x.ConversationId },
                    principalSchema: "knowledge",
                    principalTable: "Conversations",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Chunks",
            schema: "knowledge",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TenantId = table.Column<string>(type: "text", nullable: false),
                DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                DocumentVersion = table.Column<int>(type: "integer", nullable: false),
                Ordinal = table.Column<int>(type: "integer", nullable: false),
                Text = table.Column<string>(type: "text", nullable: false),
                PageNumber = table.Column<int>(type: "integer", nullable: true),
                Section = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Chunks", x => x.Id);
                table.ForeignKey(
                    name: "FK_Chunks_Documents_TenantId_DocumentId",
                    columns: x => new { x.TenantId, x.DocumentId },
                    principalSchema: "knowledge",
                    principalTable: "Documents",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Chunks_TenantId_DocumentId_DocumentVersion_Ordinal",
            schema: "knowledge",
            table: "Chunks",
            columns: new[] { "TenantId", "DocumentId", "DocumentVersion", "Ordinal" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Collections_TenantId_OwnerId",
            schema: "knowledge",
            table: "Collections",
            columns: new[] { "TenantId", "OwnerId" });

        migrationBuilder.CreateIndex(
            name: "IX_Conversations_TenantId_OwnerId",
            schema: "knowledge",
            table: "Conversations",
            columns: new[] { "TenantId", "OwnerId" });

        migrationBuilder.CreateIndex(
            name: "IX_Documents_TenantId_CollectionId",
            schema: "knowledge",
            table: "Documents",
            columns: new[] { "TenantId", "CollectionId" });

        migrationBuilder.CreateIndex(
            name: "IX_Members_TenantId_CollectionId_UserId",
            schema: "knowledge",
            table: "Members",
            columns: new[] { "TenantId", "CollectionId", "UserId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Messages_TenantId_ConversationId",
            schema: "knowledge",
            table: "Messages",
            columns: new[] { "TenantId", "ConversationId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Chunks",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "Members",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "Messages",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "Documents",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "Conversations",
            schema: "knowledge");

        migrationBuilder.DropTable(
            name: "Collections",
            schema: "knowledge");
    }
}
