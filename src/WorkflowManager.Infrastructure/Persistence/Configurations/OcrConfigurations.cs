using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The jobs of the OCR of the CMS.
/// </summary>
/// <remarks>
/// The tables are the ones of the Correspondence Management System, and the names of the
/// tables of the CMS are written down in the CMS itself: the platform stores them and
/// serves them, and a name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class OcrJobEntityConfiguration : IEntityTypeConfiguration<OcrJobEntity>
{
    public void Configure(EntityTypeBuilder<OcrJobEntity> builder)
    {
        builder.ToTable("ocr_jobs");

        // The identity of a job is scoped by the tenant, like every other identity of the
        // platform: two tenants may hold a job of the same identifier.
        builder.HasKey(job => new { job.Id, job.TenantId });

        builder.Property(job => job.TenantId).HasMaxLength(128);
        builder.Property(job => job.Status).HasMaxLength(16);
        builder.Property(job => job.ErrorCode).HasMaxLength(32);

        // The sweeper reads the jobs that are still waiting or still working, so those
        // two states and the moment of the last change are indexed together.
        builder.HasIndex(job => new { job.Status, job.UpdatedAtUtc });
    }
}

/// <summary>
/// The pages that were read from an attachment of a correspondence.
/// </summary>
public sealed class OcrPageEntityConfiguration : IEntityTypeConfiguration<OcrPageEntity>
{
    public void Configure(EntityTypeBuilder<OcrPageEntity> builder)
    {
        builder.ToTable("ocr_pages");

        // A page is identified by its job and by its number: the write is an upsert on
        // that pair, so the same job may be relayed again and the pages are replaced
        // rather than duplicated.
        builder.HasKey(page => new { page.OcrJobId, page.PageNo, page.TenantId });

        builder.Property(page => page.TenantId).HasMaxLength(128);
        builder.Property(page => page.Language).HasMaxLength(16);
        builder.Property(page => page.Classification).HasMaxLength(16);
    }
}

/// <summary>
/// The index of the clean text of the OCR of the CMS.
/// </summary>
public sealed class OcrIndexEntryEntityConfiguration : IEntityTypeConfiguration<OcrIndexEntryEntity>
{
    public void Configure(EntityTypeBuilder<OcrIndexEntryEntity> builder)
    {
        builder.ToTable("ocr_search_index");

        builder.HasKey(entry => new { entry.Id, entry.TenantId });

        builder.Property(entry => entry.TenantId).HasMaxLength(128);
        builder.Property(entry => entry.Classification).HasMaxLength(16);

        // The folded text is computed by the database: it is the folding of the text of
        // the row, and a write may not set it to something else.
        builder.Property(entry => entry.FoldedText)
            .HasComputedColumnSql("workflow_mgr.normalize_arabic(\"Text\")", stored: true);

        // One row per page of an attachment: the write of the index replaces the row of
        // the same page rather than adding a second copy of it.
        builder.HasIndex(entry => new
        {
            entry.TenantId,
            entry.CorrespondenceId,
            entry.AttachmentId,
            entry.PageNo,
        }).IsUnique();
    }
}
