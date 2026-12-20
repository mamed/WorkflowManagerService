using Microsoft.EntityFrameworkCore.Migrations;
using WorkflowManager.Infrastructure.Observability;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The table of the diagnostic logs.
    /// </summary>
    /// <remarks>
    /// The table belongs to the platform: the sink created it on its own, and the
    /// statement that creates a table needs a privilege that the log role of a
    /// least-privilege deployment does not have - every log was lost without a word. The
    /// platform creates the table, and the role that writes the logs needs nothing but the
    /// right to write into it.
    /// </remarks>
    public partial class AddDiagnosticLogTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DiagnosticLogTable.CreateTableSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"DROP TABLE IF EXISTS {DiagnosticLogTable.QualifiedName};");
        }
    }
}
