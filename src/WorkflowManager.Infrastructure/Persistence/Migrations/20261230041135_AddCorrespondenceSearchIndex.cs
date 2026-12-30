using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCorrespondenceSearchIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The trigram half of the search needs the extension, and the extension is put
            // into the schema of the platform: the operators and the classes of the
            // extension live beside the tables they serve, so a statement names them
            // with the schema (`OPERATOR(workflow_mgr.%>)`, `workflow_mgr.gin_trgm_ops`).
            //
            // The extension is moved into the schema of the platform even when it was
            // already there: a database that was built before this migration may carry
            // the extension in another schema, and the statements of the platform name
            // the operators and the classes with the schema of the platform.
            migrationBuilder.Sql(
                """
                CREATE EXTENSION IF NOT EXISTS pg_trgm WITH SCHEMA workflow_mgr;
                ALTER EXTENSION pg_trgm SET SCHEMA workflow_mgr;
                """);

            // The folding of the Arabic is one function, and it lives in the database: the
            // text of the index and the words of the query are folded by the same
            // function, so the two cannot drift apart. A second implementation — one in
            // the code of the platform — would be a second truth, and the two would
            // eventually answer differently for the same word.
            //
            // The function folds the letters that are written in more than one way
            // (the hamza of the alef, the alef of the maqsura, the ta marbuta, the
            // hamza of the waw and of the ya), and it takes the marks of the
            // pronunciation and the tatweel away, so a word that was written with them
            // is found when it is looked for without them.
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION workflow_mgr.normalize_arabic(value text)
                RETURNS text
                LANGUAGE sql
                IMMUTABLE
                STRICT
                PARALLEL SAFE
                AS $function$
                    SELECT translate(
                        translate(
                            replace(value, 'ـ', ''),
                            'ًٌٍَُِّْٕٖٓٔٗ٘', ''),
                        'أإآٱىةؤئ', 'اااايهوي');
                $function$;
                """);

            // The rows that are already in the index are folded again, so the rows of
            // yesterday answer a search the way the rows of today answer it.
            migrationBuilder.Sql(
                """
                UPDATE workflow_mgr.ocr_search_index
                SET "Tsv" = to_tsvector('simple', workflow_mgr.normalize_arabic("Text"));
                """);

            // The index of the folded text: the trigram half of the search reads it, and
            // the expression is the folding of the function of the database — the index
            // and the statement fold the text the same way.
            migrationBuilder.Sql(
                """
                CREATE INDEX "IX_ocr_search_index_TextTrgm"
                ON workflow_mgr.ocr_search_index
                USING gin (workflow_mgr.normalize_arabic("Text") workflow_mgr.gin_trgm_ops);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DROP INDEX IF EXISTS workflow_mgr."IX_ocr_search_index_TextTrgm";
                """);

            migrationBuilder.Sql(
                """
                UPDATE workflow_mgr.ocr_search_index
                SET "Tsv" = to_tsvector('simple', "Text");
                """);

            migrationBuilder.Sql(
                """
                DROP FUNCTION IF EXISTS workflow_mgr.normalize_arabic(text);
                """);

            // The extension is left alone: it may have been there before this migration
            // (`CREATE EXTENSION IF NOT EXISTS`), and an extension that another part of
            // the database uses is not the business of this migration to remove.
        }
    }
}
