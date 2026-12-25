using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCorrespondenceLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "correspondence_links",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CorrespondenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    LinkedCorrespondenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    LinkType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_correspondence_links", x => new { x.Id, x.TenantId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_correspondence_links_TenantId_CorrespondenceId_LinkedCorres~",
                schema: "workflow_mgr",
                table: "correspondence_links",
                columns: new[] { "TenantId", "CorrespondenceId", "LinkedCorrespondenceId", "LinkType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_correspondence_links_TenantId_LinkedCorrespondenceId",
                schema: "workflow_mgr",
                table: "correspondence_links",
                columns: new[] { "TenantId", "LinkedCorrespondenceId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "correspondence_links",
                schema: "workflow_mgr");
        }
    }
}
