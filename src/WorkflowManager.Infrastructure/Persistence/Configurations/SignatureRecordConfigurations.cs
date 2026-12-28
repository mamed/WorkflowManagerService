using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Core.Signatures;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The records of the signatures of the documents of the CMS (D18, D51).
/// </summary>
/// <remarks>
/// The table is one of the tables of the Correspondence Management System that the
/// platform stores, and the names of the tables of the CMS are written down in the CMS
/// itself: the platform stores them and serves them, and a name of the platform is never
/// taken by a table of the CMS.
/// <para>
/// The records are written once: a signature is a fact, and there is no route that
/// changes one. The same bytes of the same document, signed the same way, are one
/// signature and not two — the index of the table says so, and a write that breaks it
/// is a conflict and not a failure.
/// </para>
/// </remarks>
public sealed class SignatureRecordEntityConfiguration : IEntityTypeConfiguration<SignatureRecordEntity>
{
    public void Configure(EntityTypeBuilder<SignatureRecordEntity> builder)
    {
        builder.ToTable("signature_records");

        // The identity of a record is scoped by the tenant, like every other identity
        // of the platform: two tenants may hold a record of the same identifier.
        builder.HasKey(record => new { record.Id, record.TenantId });

        builder.Property(record => record.TenantId).HasMaxLength(128);
        builder.Property(record => record.DocumentId).HasMaxLength(SignaturePolicy.DocumentIdMaxLength);
        builder.Property(record => record.Method).HasMaxLength(32);
        builder.Property(record => record.Status).HasMaxLength(32);
        builder.Property(record => record.CertificateThumbprint)
            .HasMaxLength(SignaturePolicy.CertificateThumbprintMaxLength);
        builder.Property(record => record.TimestampToken)
            .HasMaxLength(SignaturePolicy.TimestampTokenMaxLength);
        builder.Property(record => record.RenderedPdfSha256)
            .HasMaxLength(SignaturePolicy.RenderedPdfSha256MaxLength);
        builder.Property(record => record.Classification).HasMaxLength(16);
        builder.Property(record => record.SignerUserId).HasMaxLength(SignaturePolicy.IdentityMaxLength);

        // The signatures of a document are read together, newest first.
        builder.HasIndex(record => new { record.TenantId, record.DocumentId, record.SignedAtUtc });

        // The same bytes of the same document, signed the same way, are one signature
        // and not two.
        builder.HasIndex(record => new { record.TenantId, record.DocumentId, record.RenderedPdfSha256, record.Method })
            .IsUnique();
    }
}
