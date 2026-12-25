using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The correspondences of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System, and the names of the
/// tables of the CMS are written down in the CMS itself: the platform stores them and
/// serves them, and a name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class CorrespondenceEntityConfiguration : IEntityTypeConfiguration<CorrespondenceEntity>
{
    public void Configure(EntityTypeBuilder<CorrespondenceEntity> builder)
    {
        builder.ToTable("correspondences");

        // The identity of an item is scoped by the tenant, like every other identity of
        // the platform: two tenants may hold an item of the same identifier.
        builder.HasKey(correspondence => new { correspondence.Id, correspondence.TenantId });

        builder.Property(correspondence => correspondence.TenantId).HasMaxLength(128);
        builder.Property(correspondence => correspondence.HolderUserId).HasMaxLength(128);
        builder.Property(correspondence => correspondence.CreatedByUserId).HasMaxLength(128);
        builder.Property(correspondence => correspondence.Type).HasMaxLength(32);
        builder.Property(correspondence => correspondence.State).HasMaxLength(64);
        builder.Property(correspondence => correspondence.Classification).HasMaxLength(32);
        builder.Property(correspondence => correspondence.Subject).HasMaxLength(1000);
        builder.Property(correspondence => correspondence.CorrespondentName).HasMaxLength(500);
        builder.Property(correspondence => correspondence.RefNumber).HasMaxLength(64);

        // The boxes of the caller are read by the state of the item and by the user who
        // holds it.
        builder.HasIndex(correspondence => new { correspondence.TenantId, correspondence.State });
        builder.HasIndex(correspondence => new { correspondence.TenantId, correspondence.HolderUserId, correspondence.State });

        // The placeholder of a draft is what makes the submit idempotent, so it is one
        // draft and it cannot be asked for twice.
        builder.HasIndex(correspondence => new { correspondence.TenantId, correspondence.DraftPlaceholder })
            .IsUnique();

        // The number of the sequence is given to one item and to no other.
        builder.HasIndex(correspondence => new { correspondence.TenantId, correspondence.RefNumber })
            .IsUnique()
            .HasFilter("\"RefNumber\" IS NOT NULL");
    }
}
