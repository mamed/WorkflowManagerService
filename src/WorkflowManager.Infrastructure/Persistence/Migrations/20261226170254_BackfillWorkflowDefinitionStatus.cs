using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackfillWorkflowDefinitionStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A definition that was deprecated before the envelope existed carries the
            // flag and not the state, and the state and the flag of the activity are one
            // fact: the state of a row that is not active is 'deprecated'. Without this
            // the platform would publish a definition that cannot be started as an
            // active one.
            migrationBuilder.Sql(
                """
                UPDATE workflow_mgr.workflow_definitions
                SET "Status" = 'deprecated'
                WHERE "IsActive" = false AND "Status" = 'active';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The state of a deprecated row cannot be read back: the row was deprecated
            // before the envelope existed, and the migration that added the state does
            // not know which rows they were.
        }
    }
}
