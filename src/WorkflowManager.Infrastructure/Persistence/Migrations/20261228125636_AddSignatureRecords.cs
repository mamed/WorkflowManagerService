using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WorkflowManager.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSignatureRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "signature_records",
                schema: "workflow_mgr",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DocumentId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CertificateThumbprint = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    TimestampToken = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: true),
                    RenderedPdfSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Classification = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SignedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SignerUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    SignatureBytes = table.Column<byte[]>(type: "bytea", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_signature_records", x => new { x.Id, x.TenantId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_signature_records_TenantId_DocumentId_RenderedPdfSha256_Met~",
                schema: "workflow_mgr",
                table: "signature_records",
                columns: new[] { "TenantId", "DocumentId", "RenderedPdfSha256", "Method" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_signature_records_TenantId_DocumentId_SignedAtUtc",
                schema: "workflow_mgr",
                table: "signature_records",
                columns: new[] { "TenantId", "DocumentId", "SignedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "signature_records",
                schema: "workflow_mgr");
        }
    }
}
