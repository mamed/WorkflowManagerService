using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCorrespondences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "correspondences",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    HolderUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedByUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    State = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Classification = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Subject = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Body = table.Column<string>(type: "text", nullable: true),
                    CorrespondentName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CorrespondentId = table.Column<Guid>(type: "uuid", nullable: true),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: true),
                    DueAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DraftPlaceholder = table.Column<Guid>(type: "uuid", nullable: false),
                    RefNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsHidden = table.Column<bool>(type: "boolean", nullable: false),
                    HiddenUntilUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FirstViewAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_correspondences", x => new { x.Id, x.TenantId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_correspondences_TenantId_DraftPlaceholder",
                schema: "workflow_mgr",
                table: "correspondences",
                columns: new[] { "TenantId", "DraftPlaceholder" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_correspondences_TenantId_HolderUserId_State",
                schema: "workflow_mgr",
                table: "correspondences",
                columns: new[] { "TenantId", "HolderUserId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_correspondences_TenantId_RefNumber",
                schema: "workflow_mgr",
                table: "correspondences",
                columns: new[] { "TenantId", "RefNumber" },
                unique: true,
                filter: "\"RefNumber\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_correspondences_TenantId_State",
                schema: "workflow_mgr",
                table: "correspondences",
                columns: new[] { "TenantId", "State" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "correspondences",
                schema: "workflow_mgr");
        }
    }
}
