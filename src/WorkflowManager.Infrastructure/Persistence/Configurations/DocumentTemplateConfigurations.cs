using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The templates of the documents of the CMS and the versions of them.
/// </summary>
/// <remarks>
/// The tables are the ones of the Correspondence Management System, and the names of
/// the tables of the CMS are written down in the CMS itself: the platform stores them and
/// serves them, and a name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class DocumentTemplateEntityConfiguration : IEntityTypeConfiguration<DocumentTemplateEntity>
{
    public void Configure(EntityTypeBuilder<DocumentTemplateEntity> builder)
    {
        builder.ToTable("document_templates");

        // The identity of a template is scoped by the tenant, like every other identity
        // of the platform: two tenants may hold a template of the same identifier.
        builder.HasKey(template => new { template.Id, template.TenantId });

        builder.Property(template => template.TenantId).HasMaxLength(128);
        builder.Property(template => template.Code).HasMaxLength(DocumentTemplatePolicy.CodeMaxLength);
        builder.Property(template => template.NameAr).HasMaxLength(DocumentTemplatePolicy.NameMaxLength);
        builder.Property(template => template.NameEn).HasMaxLength(DocumentTemplatePolicy.NameMaxLength);
        builder.Property(template => template.Kind).HasMaxLength(16);
        builder.Property(template => template.Classification).HasMaxLength(16);
        builder.Property(template => template.Status).HasMaxLength(32);
        builder.Property(template => template.CreatedBy).HasMaxLength(128);

        // The token of the row: a write that lost the race against another request is
        // refused instead of overwriting the change of the other one.
        builder.Property(template => template.Version).IsConcurrencyToken();

        // The studio is read per tenant and per level: a template of a level the caller
        // may not see is left out of the page, so the page is read by the level.
        builder.HasIndex(template => new { template.TenantId, template.Classification });

        // The code of a template is the name the house knows it by, and it is unique
        // inside the tenant.
        builder.HasIndex(template => new { template.TenantId, template.Code }).IsUnique();
    }
}

/// <summary>
/// The versions of the templates of the documents of the CMS.
/// </summary>
/// <remarks>
/// The versions are append-only, so the number of a version is unique for a template,
/// and a version that is approved is never written again.
/// </remarks>
public sealed class DocumentTemplateVersionEntityConfiguration : IEntityTypeConfiguration<DocumentTemplateVersionEntity>
{
    public void Configure(EntityTypeBuilder<DocumentTemplateVersionEntity> builder)
    {
        builder.ToTable("document_template_versions");

        builder.HasKey(version => new { version.Id, version.TenantId });

        builder.Property(version => version.TenantId).HasMaxLength(128);
        builder.Property(version => version.StorageKey).HasMaxLength(DocumentTemplatePolicy.StorageKeyMaxLength);
        builder.Property(version => version.ContentSha256).HasMaxLength(DocumentTemplatePolicy.Sha256MaxLength);
        builder.Property(version => version.Classification).HasMaxLength(16);
        builder.Property(version => version.Status).HasMaxLength(32);
        builder.Property(version => version.Author).HasMaxLength(128);
        builder.Property(version => version.ApprovedBy).HasMaxLength(128);

        // The reason of a refusal is the reason of the officer and it stays with the
        // version: the column is as long as the rule of the domain says, and the two
        // never drift apart.
        builder.Property(version => version.RefusalReason).HasMaxLength(DocumentTemplatePolicy.RefusalReasonMaxLength);

        // The token of the row: a write that lost the race against another request is
        // refused instead of overwriting the change of the other one.
        builder.Property(version => version.Version).IsConcurrencyToken();

        // The versions of a template are read together, oldest first, and the number of
        // the next version is the number after the last one.
        builder.HasIndex(version => new { version.TenantId, version.TemplateId });
        builder.HasIndex(version => new { version.TenantId, version.TemplateId, version.VersionNumber }).IsUnique();
    }
}

/// <summary>
/// The lock of a document that is rendered (A-18).
/// </summary>
/// <remarks>
/// The lock is a row of its own, and the claim of it is one statement: the key of the
/// row is the tenant and the document, so one document of a tenant has one lock, and the
/// claim of it never waits for the claim of another document.
/// </remarks>
public sealed class RenderedDocumentLockEntityConfiguration : IEntityTypeConfiguration<RenderedDocumentLockEntity>
{
    public void Configure(EntityTypeBuilder<RenderedDocumentLockEntity> builder)
    {
        builder.ToTable("rendered_document_locks");

        builder.HasKey(row => new { row.TenantId, row.DocumentId });

        builder.Property(row => row.TenantId).HasMaxLength(128);
        builder.Property(row => row.DocumentId).HasMaxLength(64);
        builder.Property(row => row.HolderUserId).HasMaxLength(128);
    }
}

/// <summary>
/// The records of the documents that were rendered (D36, A-18).
/// </summary>
/// <remarks>
/// The records are append-only: a document that is rendered again gets a new record, and
/// the lock of the document lives in a table of its own.
/// </remarks>
public sealed class RenderedDocumentEntityConfiguration : IEntityTypeConfiguration<RenderedDocumentEntity>
{
    public void Configure(EntityTypeBuilder<RenderedDocumentEntity> builder)
    {
        builder.ToTable("rendered_documents");

        builder.HasKey(document => new { document.Id, document.TenantId });

        builder.Property(document => document.TenantId).HasMaxLength(128);
        builder.Property(document => document.DocumentId).HasMaxLength(64);
        builder.Property(document => document.Sha256).HasMaxLength(64);
        builder.Property(document => document.StorageKey).HasMaxLength(512);
        builder.Property(document => document.Classification).HasMaxLength(16);
        builder.Property(document => document.RenderedBy).HasMaxLength(128);

        // The records of a document are read together, newest first.
        builder.HasIndex(document => new { document.TenantId, document.DocumentId, document.RenderedAtUtc });
    }
}
