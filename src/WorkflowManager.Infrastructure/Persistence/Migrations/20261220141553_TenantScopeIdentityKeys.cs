using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantScopeIdentityKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_group_members_groups_GroupId",
                schema: "workflow_mgr",
                table: "group_members");

            migrationBuilder.DropForeignKey(
                name: "FK_group_members_users_UserId",
                schema: "workflow_mgr",
                table: "group_members");

            migrationBuilder.DropForeignKey(
                name: "FK_user_roles_users_UserId",
                schema: "workflow_mgr",
                table: "user_roles");

            migrationBuilder.DropPrimaryKey(
                name: "PK_users",
                schema: "workflow_mgr",
                table: "users");

            migrationBuilder.DropPrimaryKey(
                name: "PK_user_roles",
                schema: "workflow_mgr",
                table: "user_roles");

            migrationBuilder.DropPrimaryKey(
                name: "PK_groups",
                schema: "workflow_mgr",
                table: "groups");

            migrationBuilder.DropPrimaryKey(
                name: "PK_group_members",
                schema: "workflow_mgr",
                table: "group_members");

            migrationBuilder.DropIndex(
                name: "IX_group_members_UserId",
                schema: "workflow_mgr",
                table: "group_members");

            migrationBuilder.AddColumn<string>(
                name: "TenantId",
                schema: "workflow_mgr",
                table: "user_roles",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TenantId",
                schema: "workflow_mgr",
                table: "group_members",
                type: "character varying(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            // The tenant of a membership is the tenant of its group, and the tenant of a
            // role grant is the tenant of its user. The rows are filled before the keys
            // change, so a database that already holds rows keeps them and stays correct.
            migrationBuilder.Sql(
                """
                UPDATE "workflow_mgr"."group_members" AS membership
                SET "TenantId" = grp."TenantId"
                FROM "workflow_mgr"."groups" AS grp
                WHERE grp."GroupId" = membership."GroupId";

                UPDATE "workflow_mgr"."user_roles" AS grant_row
                SET "TenantId" = user_row."TenantId"
                FROM "workflow_mgr"."users" AS user_row
                WHERE user_row."UserId" = grant_row."UserId";
                """);

            migrationBuilder.AddPrimaryKey(
                name: "PK_users",
                schema: "workflow_mgr",
                table: "users",
                columns: new[] { "TenantId", "UserId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_user_roles",
                schema: "workflow_mgr",
                table: "user_roles",
                columns: new[] { "TenantId", "UserId", "RoleId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_groups",
                schema: "workflow_mgr",
                table: "groups",
                columns: new[] { "TenantId", "GroupId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_group_members",
                schema: "workflow_mgr",
                table: "group_members",
                columns: new[] { "TenantId", "GroupId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_group_members_TenantId_UserId",
                schema: "workflow_mgr",
                table: "group_members",
                columns: new[] { "TenantId", "UserId" });

            migrationBuilder.AddForeignKey(
                name: "FK_group_members_groups_TenantId_GroupId",
                schema: "workflow_mgr",
                table: "group_members",
                columns: new[] { "TenantId", "GroupId" },
                principalSchema: "workflow_mgr",
                principalTable: "groups",
                principalColumns: new[] { "TenantId", "GroupId" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_group_members_users_TenantId_UserId",
                schema: "workflow_mgr",
                table: "group_members",
                columns: new[] { "TenantId", "UserId" },
                principalSchema: "workflow_mgr",
                principalTable: "users",
                principalColumns: new[] { "TenantId", "UserId" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_user_roles_users_TenantId_UserId",
                schema: "workflow_mgr",
                table: "user_roles",
                columns: new[] { "TenantId", "UserId" },
                principalSchema: "workflow_mgr",
                principalTable: "users",
                principalColumns: new[] { "TenantId", "UserId" },
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_group_members_groups_TenantId_GroupId",
                schema: "workflow_mgr",
                table: "group_members");

            migrationBuilder.DropForeignKey(
                name: "FK_group_members_users_TenantId_UserId",
                schema: "workflow_mgr",
                table: "group_members");

            migrationBuilder.DropForeignKey(
                name: "FK_user_roles_users_TenantId_UserId",
                schema: "workflow_mgr",
                table: "user_roles");

            migrationBuilder.DropPrimaryKey(
                name: "PK_users",
                schema: "workflow_mgr",
                table: "users");

            migrationBuilder.DropPrimaryKey(
                name: "PK_user_roles",
                schema: "workflow_mgr",
                table: "user_roles");

            migrationBuilder.DropPrimaryKey(
                name: "PK_groups",
                schema: "workflow_mgr",
                table: "groups");

            migrationBuilder.DropPrimaryKey(
                name: "PK_group_members",
                schema: "workflow_mgr",
                table: "group_members");

            migrationBuilder.DropIndex(
                name: "IX_group_members_TenantId_UserId",
                schema: "workflow_mgr",
                table: "group_members");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "workflow_mgr",
                table: "user_roles");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "workflow_mgr",
                table: "group_members");

            migrationBuilder.AddPrimaryKey(
                name: "PK_users",
                schema: "workflow_mgr",
                table: "users",
                column: "UserId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_user_roles",
                schema: "workflow_mgr",
                table: "user_roles",
                columns: new[] { "UserId", "RoleId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_groups",
                schema: "workflow_mgr",
                table: "groups",
                column: "GroupId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_group_members",
                schema: "workflow_mgr",
                table: "group_members",
                columns: new[] { "GroupId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_group_members_UserId",
                schema: "workflow_mgr",
                table: "group_members",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_group_members_groups_GroupId",
                schema: "workflow_mgr",
                table: "group_members",
                column: "GroupId",
                principalSchema: "workflow_mgr",
                principalTable: "groups",
                principalColumn: "GroupId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_group_members_users_UserId",
                schema: "workflow_mgr",
                table: "group_members",
                column: "UserId",
                principalSchema: "workflow_mgr",
                principalTable: "users",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_user_roles_users_UserId",
                schema: "workflow_mgr",
                table: "user_roles",
                column: "UserId",
                principalSchema: "workflow_mgr",
                principalTable: "users",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
