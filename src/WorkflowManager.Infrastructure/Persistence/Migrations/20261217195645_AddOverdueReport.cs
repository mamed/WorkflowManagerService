using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOverdueReport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_workflow_instances_DueAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OverdueReportedAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instances_DueAtUtc_OverdueReportedAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances",
                columns: new[] { "DueAtUtc", "OverdueReportedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_workflow_instances_DueAtUtc_OverdueReportedAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances");

            migrationBuilder.DropColumn(
                name: "OverdueReportedAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instances_DueAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances",
                column: "DueAtUtc");
        }
    }
}
