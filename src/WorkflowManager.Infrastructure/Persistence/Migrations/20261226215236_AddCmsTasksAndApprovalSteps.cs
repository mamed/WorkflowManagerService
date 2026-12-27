using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCmsTasksAndApprovalSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PublishedContext",
                schema: "workflow_mgr",
                table: "workflow_instances",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "approval_steps",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TaskId = table.Column<Guid>(type: "uuid", nullable: false),
                    CorrespondenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    StageNo = table.Column<int>(type: "integer", nullable: false),
                    Mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequiredCount = table.Column<int>(type: "integer", nullable: false),
                    ApproverUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Decision = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DecidedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Classification = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DecidedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RowVersion = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_steps", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cms_tasks",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CorrespondenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    WorkflowInstanceId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssigneeUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    AssigneeGroupId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DueAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Classification = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EscalatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RowVersion = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cms_tasks", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_approval_steps_TenantId_ApproverUserId_Decision",
                schema: "workflow_mgr",
                table: "approval_steps",
                columns: new[] { "TenantId", "ApproverUserId", "Decision" });

            migrationBuilder.CreateIndex(
                name: "IX_approval_steps_TenantId_TaskId_StageNo_ApproverUserId",
                schema: "workflow_mgr",
                table: "approval_steps",
                columns: new[] { "TenantId", "TaskId", "StageNo", "ApproverUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cms_tasks_TenantId_AssigneeGroupId_Status",
                schema: "workflow_mgr",
                table: "cms_tasks",
                columns: new[] { "TenantId", "AssigneeGroupId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_cms_tasks_TenantId_AssigneeUserId_Status",
                schema: "workflow_mgr",
                table: "cms_tasks",
                columns: new[] { "TenantId", "AssigneeUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_cms_tasks_TenantId_DueAtUtc_Status",
                schema: "workflow_mgr",
                table: "cms_tasks",
                columns: new[] { "TenantId", "DueAtUtc", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "approval_steps",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "cms_tasks",
                schema: "workflow_mgr");

            migrationBuilder.DropColumn(
                name: "PublishedContext",
                schema: "workflow_mgr",
                table: "workflow_instances");
        }
    }
}
