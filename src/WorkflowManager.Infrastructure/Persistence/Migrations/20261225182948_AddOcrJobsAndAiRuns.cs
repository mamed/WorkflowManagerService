using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOcrJobsAndAiRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_runs",
                schema: "workflow_mgr",
                columns: table => new
                {
                    RunId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CorrespondenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    TemplateId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    TemplateVersion = table.Column<int>(type: "integer", nullable: true),
                    Classification = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    LastEventId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ReservationId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_runs", x => new { x.RunId, x.TenantId });
                });

            migrationBuilder.CreateTable(
                name: "ocr_jobs",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CorrespondenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttachmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PagesTotal = table.Column<int>(type: "integer", nullable: true),
                    PagesDone = table.Column<int>(type: "integer", nullable: false),
                    QualityOk = table.Column<bool>(type: "boolean", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ocr_jobs", x => new { x.Id, x.TenantId });
                });

            migrationBuilder.CreateTable(
                name: "ocr_pages",
                schema: "workflow_mgr",
                columns: table => new
                {
                    OcrJobId = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    PageNo = table.Column<int>(type: "integer", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false),
                    Confidence = table.Column<double>(type: "double precision", nullable: false),
                    Language = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Classification = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ocr_pages", x => new { x.OcrJobId, x.PageNo, x.TenantId });
                });

            migrationBuilder.CreateTable(
                name: "ocr_search_index",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CorrespondenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttachmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PageNo = table.Column<int>(type: "integer", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false),
                    // The searchable vector of the clean text. It is written by the store
                    // of the index and not by the model, so it is not a column of the
                    // entity: the search of M4-T4 is what reads it.
                    Tsv = table.Column<string>(type: "tsvector", nullable: true),
                    Classification = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ocr_search_index", x => new { x.Id, x.TenantId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_runs_TenantId_CorrespondenceId",
                schema: "workflow_mgr",
                table: "ai_runs",
                columns: new[] { "TenantId", "CorrespondenceId" });

            migrationBuilder.CreateIndex(
                name: "IX_ocr_jobs_Status_UpdatedAtUtc",
                schema: "workflow_mgr",
                table: "ocr_jobs",
                columns: new[] { "Status", "UpdatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ocr_search_index_TenantId_CorrespondenceId_AttachmentId_Pag~",
                schema: "workflow_mgr",
                table: "ocr_search_index",
                columns: new[] { "TenantId", "CorrespondenceId", "AttachmentId", "PageNo" },
                unique: true);

            // The index of the searchable vector: the search of the CMS looks the text of
            // the pages up through it.
            migrationBuilder.Sql(
                "CREATE INDEX IX_ocr_search_index_Tsv ON workflow_mgr.ocr_search_index USING gin (\"Tsv\");");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_runs",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "ocr_jobs",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "ocr_pages",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "ocr_search_index",
                schema: "workflow_mgr");
        }
    }
}
