using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRefNumberIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ref_number_idempotency",
                schema: "workflow_mgr",
                columns: table => new
                {
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RequestKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CorrespondenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    RefNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DraftPlaceholder = table.Column<Guid>(type: "uuid", nullable: false),
                    SequenceName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AllocatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ref_number_idempotency", x => new { x.TenantId, x.RequestKey });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ref_number_idempotency",
                schema: "workflow_mgr");
        }
    }
}
