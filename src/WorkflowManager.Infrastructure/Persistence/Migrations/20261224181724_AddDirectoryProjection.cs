using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDirectoryProjection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "directory_org_units",
                schema: "workflow_mgr",
                columns: table => new
                {
                    OrgUnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    NameAr = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ParentOrgUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_directory_org_units", x => new { x.OrgUnitId, x.TenantId });
                });

            migrationBuilder.CreateTable(
                name: "directory_users",
                schema: "workflow_mgr",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    JobTitle = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    OrgUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrgUnitName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ManagerOf = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_directory_users", x => new { x.UserId, x.TenantId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_directory_org_units_TenantId_Name",
                schema: "workflow_mgr",
                table: "directory_org_units",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_directory_org_units_TenantId_ParentOrgUnitId",
                schema: "workflow_mgr",
                table: "directory_org_units",
                columns: new[] { "TenantId", "ParentOrgUnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_directory_users_TenantId_DisplayName",
                schema: "workflow_mgr",
                table: "directory_users",
                columns: new[] { "TenantId", "DisplayName" });

            migrationBuilder.CreateIndex(
                name: "IX_directory_users_TenantId_ManagerOf",
                schema: "workflow_mgr",
                table: "directory_users",
                columns: new[] { "TenantId", "ManagerOf" });

            migrationBuilder.CreateIndex(
                name: "IX_directory_users_TenantId_OrgUnitId",
                schema: "workflow_mgr",
                table: "directory_users",
                columns: new[] { "TenantId", "OrgUnitId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "directory_org_units",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "directory_users",
                schema: "workflow_mgr");
        }
    }
}
