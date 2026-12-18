using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCompositeQueryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_TenantId_MessageType_OccurredAtUtc",
                schema: "workflow_mgr",
                table: "outbox_messages",
                columns: new[] { "TenantId", "MessageType", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_approval_tasks_Status_ExpiresAtUtc",
                schema: "workflow_mgr",
                table: "approval_tasks",
                columns: new[] { "Status", "ExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_outbox_messages_TenantId_MessageType_OccurredAtUtc",
                schema: "workflow_mgr",
                table: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "IX_approval_tasks_Status_ExpiresAtUtc",
                schema: "workflow_mgr",
                table: "approval_tasks");
        }
    }
}
