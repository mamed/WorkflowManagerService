using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceLevel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DueAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ServiceLevelMinutes",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instances_DueAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances",
                column: "DueAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_workflow_instances_DueAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances");

            migrationBuilder.DropColumn(
                name: "DueAtUtc",
                schema: "workflow_mgr",
                table: "workflow_instances");

            migrationBuilder.DropColumn(
                name: "ServiceLevelMinutes",
                schema: "workflow_mgr",
                table: "workflow_definitions");
        }
    }
}
