using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReferenceNumbers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ref_number_allocations",
                schema: "workflow_mgr",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DraftPlaceholder = table.Column<Guid>(type: "uuid", nullable: false),
                    CorrespondenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    RefNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SequenceName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AllocatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ref_number_allocations", x => new { x.TenantId, x.DraftPlaceholder });
                });

            migrationBuilder.CreateTable(
                name: "ref_number_sequences",
                schema: "workflow_mgr",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    SequenceName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    NextValue = table.Column<long>(type: "bigint", nullable: false),
                    Prefix = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ref_number_sequences", x => new { x.TenantId, x.SequenceName });
                });

            migrationBuilder.CreateIndex(
                name: "IX_ref_number_allocations_TenantId_CorrespondenceId",
                schema: "workflow_mgr",
                table: "ref_number_allocations",
                columns: new[] { "TenantId", "CorrespondenceId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ref_number_allocations",
                schema: "workflow_mgr");

            migrationBuilder.DropTable(
                name: "ref_number_sequences",
                schema: "workflow_mgr");
        }
    }
}
