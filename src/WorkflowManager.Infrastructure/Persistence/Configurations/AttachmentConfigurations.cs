using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The attachments and the notes of the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The tables are the ones of the Correspondence Management System, and the names of the
/// tables of the CMS are written down in the CMS itself: the platform stores them and
/// serves them, and a name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class AttachmentEntityConfiguration : IEntityTypeConfiguration<AttachmentEntity>
{
    public void Configure(EntityTypeBuilder<AttachmentEntity> builder)
    {
        builder.ToTable("attachments");

        // The identity of an attachment is scoped by the tenant, like every other identity
        // of the platform: two tenants may hold an attachment of the same identifier.
        builder.HasKey(attachment => new { attachment.Id, attachment.TenantId });

        builder.Property(attachment => attachment.TenantId).HasMaxLength(128);
        builder.Property(attachment => attachment.Kind).HasMaxLength(32);
        builder.Property(attachment => attachment.FileName).HasMaxLength(500);
        builder.Property(attachment => attachment.ContentType).HasMaxLength(200);
        builder.Property(attachment => attachment.Sha256).HasMaxLength(64);
        builder.Property(attachment => attachment.Classification).HasMaxLength(32);
        builder.Property(attachment => attachment.StorageKey).HasMaxLength(500);
        builder.Property(attachment => attachment.UploadedByUserId).HasMaxLength(128);

        // The attachments of an item are read with the item, so they are indexed by it.
        builder.HasIndex(attachment => new { attachment.TenantId, attachment.CorrespondenceId });
    }
}

/// <summary>
/// The notes of the correspondences of the CMS.
/// </summary>
public sealed class NoteEntityConfiguration : IEntityTypeConfiguration<NoteEntity>
{
    public void Configure(EntityTypeBuilder<NoteEntity> builder)
    {
        builder.ToTable("notes");

        builder.HasKey(note => new { note.Id, note.TenantId });

        builder.Property(note => note.TenantId).HasMaxLength(128);
        builder.Property(note => note.AuthorUserId).HasMaxLength(128);
        builder.Property(note => note.Classification).HasMaxLength(32);

        // The notes of an item are read with the item, so they are indexed by it.
        builder.HasIndex(note => new { note.TenantId, note.CorrespondenceId });
    }
}
