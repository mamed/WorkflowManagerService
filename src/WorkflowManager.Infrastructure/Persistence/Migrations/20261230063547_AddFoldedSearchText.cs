using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFoldedSearchText : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FoldedText",
                schema: "workflow_mgr",
                table: "ocr_search_index",
                type: "text",
                nullable: false,
                computedColumnSql: "workflow_mgr.normalize_arabic(\"Text\")",
                stored: true);

            // The index over the folded text is what the trigram half of the search
            // reads. The index over the expression is replaced by it: an index over an
            // expression has no statistics of its own, so the planner guesses how many
            // rows the trigram matches and reads the whole table when it guesses wrong.
            migrationBuilder.Sql(
                """
                CREATE INDEX "IX_ocr_search_index_FoldedText_Trgm"
                ON workflow_mgr.ocr_search_index
                USING gin ("FoldedText" workflow_mgr.gin_trgm_ops);
                """);

            migrationBuilder.Sql(
                """
                DROP INDEX IF EXISTS workflow_mgr."IX_ocr_search_index_TextTrgm";
                """);

            // The statistics of the folded text are what the planner reads to know how
            // many rows the trigram matches. The table is analysed here, so a deployment
            // that brings the schema up does not wait for the vacuum to learn it.
            migrationBuilder.Sql(
                """
                ANALYZE workflow_mgr.ocr_search_index;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP INDEX IF EXISTS workflow_mgr."IX_ocr_search_index_FoldedText_Trgm";
                """);

            migrationBuilder.DropColumn(
                name: "FoldedText",
                schema: "workflow_mgr",
                table: "ocr_search_index");

            migrationBuilder.Sql(
                """
                CREATE INDEX "IX_ocr_search_index_TextTrgm"
                ON workflow_mgr.ocr_search_index
                USING gin (workflow_mgr.normalize_arabic("Text") workflow_mgr.gin_trgm_ops);
                """);
        }
    }
}
