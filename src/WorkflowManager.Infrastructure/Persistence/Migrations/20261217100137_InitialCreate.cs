using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "workflow_mgr");

            migrationBuilder.CreateTable(
                name: "acls",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ResourceType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ResourceId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Scope = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Inheritance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ParentAclId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_acls", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "audit_events",
                schema: "workflow_mgr",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    TimestampUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CorrelationId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ActorUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Action = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ResourceType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ResourceId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Metadata = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_events", x => x.EventId);
                });

            migrationBuilder.CreateTable(
                name: "groups",
                schema: "workflow_mgr",
                columns: table => new
                {
                    GroupId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ParentGroupId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_groups", x => x.GroupId);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageType = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Payload = table.Column<string>(type: "jsonb", nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CorrelationId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "workflow_mgr",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ExternalSubjectId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Username = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.UserId);
                });

            migrationBuilder.CreateTable(
                name: "workflow_definitions",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    DefinitionPayload = table.Column<string>(type: "text", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workflow_definitions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "workflow_instances",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionVersion = table.Column<int>(type: "integer", nullable: false),
                    CorrelationId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ExternalEntityType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ExternalEntityId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    CurrentStepKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    InitiatedByUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FailureReason = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workflow_instances", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "aces",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AclId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SubjectId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    PermissionKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Effect = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Precedence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_aces", x => x.Id);
                    table.ForeignKey(
                        name: "FK_aces_acls_AclId",
                        column: x => x.AclId,
                        principalSchema: "workflow_mgr",
                        principalTable: "acls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "group_members",
                schema: "workflow_mgr",
                columns: table => new
                {
                    GroupId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    UserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    JoinedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_members", x => new { x.GroupId, x.UserId });
                    table.ForeignKey(
                        name: "FK_group_members_groups_GroupId",
                        column: x => x.GroupId,
                        principalSchema: "workflow_mgr",
                        principalTable: "groups",
                        principalColumn: "GroupId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_group_members_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "workflow_mgr",
                        principalTable: "users",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_roles",
                schema: "workflow_mgr",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RoleId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    GrantedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_roles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_user_roles_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "workflow_mgr",
                        principalTable: "users",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "approval_tasks",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InstanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    StepKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    AssignedUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    AssignedGroupId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DecisionNotes = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    DecidedByUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    DecidedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DelegatedByUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    DelegatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_tasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_approval_tasks_workflow_instances_InstanceId",
                        column: x => x.InstanceId,
                        principalSchema: "workflow_mgr",
                        principalTable: "workflow_instances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "checkpoints",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InstanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    StepKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    StatePayload = table.Column<string>(type: "text", nullable: true),
                    EngineBookmark = table.Column<string>(type: "text", nullable: true),
                    IsResumable = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checkpoints", x => x.Id);
                    table.ForeignKey(
                        name: "FK_checkpoints_workflow_instances_InstanceId",
                        column: x => x.InstanceId,
                        principalSchema: "workflow_mgr",
                        principalTable: "workflow_instances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_aces_AclId",
                schema: "workflow_mgr",
                table: "aces",
                column: "AclId");

            migrationBuilder.CreateIndex(
                name: "IX_aces_PermissionKey",
                schema: "workflow_mgr",
                table: "aces",
                column: "PermissionKey");

            migrationBuilder.CreateIndex(
                name: "IX_aces_SubjectType_SubjectId",
                schema: "workflow_mgr",
                table: "aces",
                columns: new[] { "SubjectType", "SubjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_acls_ParentAclId",
                schema: "workflow_mgr",
                table: "acls",
                column: "ParentAclId");

            migrationBuilder.CreateIndex(
                name: "IX_acls_ResourceType_ResourceId_TenantId",
                schema: "workflow_mgr",
                table: "acls",
                columns: new[] { "ResourceType", "ResourceId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_approval_tasks_InstanceId",
                schema: "workflow_mgr",
                table: "approval_tasks",
                column: "InstanceId");

            migrationBuilder.CreateIndex(
                name: "IX_approval_tasks_Status_AssignedGroupId",
                schema: "workflow_mgr",
                table: "approval_tasks",
                columns: new[] { "Status", "AssignedGroupId" });

            migrationBuilder.CreateIndex(
                name: "IX_approval_tasks_Status_AssignedUserId",
                schema: "workflow_mgr",
                table: "approval_tasks",
                columns: new[] { "Status", "AssignedUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_CorrelationId",
                schema: "workflow_mgr",
                table: "audit_events",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_TenantId_TimestampUtc",
                schema: "workflow_mgr",
                table: "audit_events",
                columns: new[] { "TenantId", "TimestampUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_checkpoints_InstanceId_Sequence",
                schema: "workflow_mgr",
                table: "checkpoints",
                columns: new[] { "InstanceId", "Sequence" });

            migrationBuilder.CreateIndex(
                name: "IX_group_members_UserId",
                schema: "workflow_mgr",
                table: "group_members",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_groups_ParentGroupId",
                schema: "workflow_mgr",
                table: "groups",
                column: "ParentGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_groups_TenantId",
                schema: "workflow_mgr",
                table: "groups",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_CorrelationId",
                schema: "workflow_mgr",
                table: "outbox_messages",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_Status_OccurredAtUtc",
                schema: "workflow_mgr",
                table: "outbox_messages",
                columns: new[] { "Status", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_users_ExternalSubjectId",
                schema: "workflow_mgr",
                table: "users",
                column: "ExternalSubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_users_TenantId",
                schema: "workflow_mgr",
                table: "users",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_definitions_Key_TenantId_Version",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                columns: new[] { "Key", "TenantId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_workflow_definitions_TenantId_IsActive",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                columns: new[] { "TenantId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instances_CorrelationId",
                schema: "workflow_mgr",
                table: "workflow_instances",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instances_ExternalEntityType_ExternalEntityId",
                schema: "workflow_mgr",
                table: "workflow_instances",
                columns: new[] { "ExternalEntityType", "ExternalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_workflow_instances_TenantId_Status",
                schema: "workflow_mgr",
                table: "workflow_instances",
                columns: new[] { "TenantId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aces",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "approval_tasks",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "audit_events",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "checkpoints",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "group_members",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "user_roles",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "workflow_definitions",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "acls",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "workflow_instances",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "groups",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "users",
                schema: "workflow_mgr");
        }
    }
}
