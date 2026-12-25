using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDelegations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "delegations",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DelegatorUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DelegateUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    StartsAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndsAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RefusalReason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_delegations", x => new { x.Id, x.TenantId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_delegations_TenantId_DelegateUserId",
                schema: "workflow_mgr",
                table: "delegations",
                columns: new[] { "TenantId", "DelegateUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_delegations_TenantId_DelegatorUserId",
                schema: "workflow_mgr",
                table: "delegations",
                columns: new[] { "TenantId", "DelegatorUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_delegations_TenantId_DelegatorUserId_DelegateUserId",
                schema: "workflow_mgr",
                table: "delegations",
                columns: new[] { "TenantId", "DelegatorUserId", "DelegateUserId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "delegations",
                schema: "workflow_mgr");
        }
    }
}
