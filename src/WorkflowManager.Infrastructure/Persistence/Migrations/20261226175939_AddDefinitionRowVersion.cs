using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDefinitionRowVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The token of the row of a definition: a write that lost the race against
            // another request is refused instead of overwriting the change of the other
            // one. The rows that are there carry the token zero, and the first write
            // that follows moves them to one.
            migrationBuilder.AddColumn<int>(
                name: "RowVersion",
                schema: "workflow_mgr",
                table: "workflow_definitions",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "workflow_mgr",
                table: "workflow_definitions");
        }
    }
}
