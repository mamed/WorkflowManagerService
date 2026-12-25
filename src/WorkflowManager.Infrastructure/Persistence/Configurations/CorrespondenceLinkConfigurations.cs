using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The links between the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The tables are the ones of the Correspondence Management System, and the names of the
/// tables of the CMS are written down in the CMS itself: the platform stores them and
/// serves them, and a name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class CorrespondenceLinkEntityConfiguration : IEntityTypeConfiguration<CorrespondenceLinkEntity>
{
    public void Configure(EntityTypeBuilder<CorrespondenceLinkEntity> builder)
    {
        builder.ToTable("correspondence_links");

        // The identity of a link is scoped by the tenant, like every other identity of
        // the platform: two tenants may hold a link of the same identifier.
        builder.HasKey(link => new { link.Id, link.TenantId });

        builder.Property(link => link.TenantId).HasMaxLength(128);
        builder.Property(link => link.LinkType).HasMaxLength(32);
        builder.Property(link => link.CreatedBy).HasMaxLength(128);

        // The same pair of items is linked once in one way: the second attempt is
        // refused by the index, and not by a query that may race with another one.
        builder.HasIndex(link => new
        {
            link.TenantId,
            link.CorrespondenceId,
            link.LinkedCorrespondenceId,
            link.LinkType,
        }).IsUnique();

        // The links of an item are read from either side, so the other end is indexed
        // as well.
        builder.HasIndex(link => new { link.TenantId, link.LinkedCorrespondenceId });
    }
}
