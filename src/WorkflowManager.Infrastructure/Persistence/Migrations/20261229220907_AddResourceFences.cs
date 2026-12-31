using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddResourceFences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "resource_fences",
                schema: "workflow_mgr",
                columns: table => new
                {
                    ResourceId = table.Column<string>(type: "text", nullable: false),
                    Fence = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resource_fences", x => x.ResourceId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "resource_fences",
                schema: "workflow_mgr");
        }
    }
}
