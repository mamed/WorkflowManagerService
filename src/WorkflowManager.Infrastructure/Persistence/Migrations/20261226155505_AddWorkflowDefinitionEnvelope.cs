using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkflowDefinitionEnvelope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Activities",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApprovedAtUtc",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovedBy",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Author",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContentSha256",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefusalReason",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                type: "character varying(1024)",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "active");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SubmittedAtUtc",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Activities",
                schema: "workflow_mgr",
                table: "workflow_definitions");

            migrationBuilder.DropColumn(
                name: "ApprovedAtUtc",
                schema: "workflow_mgr",
                table: "workflow_definitions");

            migrationBuilder.DropColumn(
                name: "ApprovedBy",
                schema: "workflow_mgr",
                table: "workflow_definitions");

            migrationBuilder.DropColumn(
                name: "Author",
                schema: "workflow_mgr",
                table: "workflow_definitions");

            migrationBuilder.DropColumn(
                name: "ContentSha256",
                schema: "workflow_mgr",
                table: "workflow_definitions");

            migrationBuilder.DropColumn(
                name: "RefusalReason",
                schema: "workflow_mgr",
                table: "workflow_definitions");

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "workflow_mgr",
                table: "workflow_definitions");

            migrationBuilder.DropColumn(
                name: "SubmittedAtUtc",
                schema: "workflow_mgr",
                table: "workflow_definitions");
        }
    }
}
