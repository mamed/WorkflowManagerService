using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IndexPendingDriveRequestedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PendingDriveRequestedAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instances_PendingDriveRequestedAtUtc_Id",
                schema: "workflow_mgr",
                table: "workflow_instances",
                columns: new[] { "PendingDriveRequestedAtUtc", "Id" },
                filter: "\"PendingDrive\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_workflow_instances_PendingDriveRequestedAtUtc_Id",
                schema: "workflow_mgr",
                table: "workflow_instances");

            migrationBuilder.DropColumn(
                name: "PendingDriveRequestedAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances");
        }
    }
}
