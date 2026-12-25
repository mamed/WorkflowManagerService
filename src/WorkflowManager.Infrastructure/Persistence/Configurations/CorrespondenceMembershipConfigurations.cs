using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The memberships of the callers in the boxes that need one of their own.
/// </summary>
/// <remarks>
/// The table is one of the tables of the Correspondence Management System, and the names
/// of the tables of the CMS are written down in the CMS itself: the platform stores them
/// and serves them, and a name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class CorrespondenceMembershipEntityConfiguration
    : IEntityTypeConfiguration<CorrespondenceMembershipEntity>
{
    public void Configure(EntityTypeBuilder<CorrespondenceMembershipEntity> builder)
    {
        builder.ToTable("correspondence_memberships");

        // The identity of a membership is scoped by the tenant, like every other identity
        // of the platform: two tenants may hold a membership of the same identifier.
        builder.HasKey(membership => new { membership.Id, membership.TenantId });

        builder.Property(membership => membership.TenantId).HasMaxLength(128);
        builder.Property(membership => membership.UserId).HasMaxLength(128);
        builder.Property(membership => membership.MembershipType).HasMaxLength(32);

        // An officer is in the box of an item once: the second attempt is refused by the
        // index, and not by a query that may race with another one.
        builder.HasIndex(membership => new
        {
            membership.TenantId,
            membership.CorrespondenceId,
            membership.UserId,
            membership.MembershipType,
        }).IsUnique();

        // The boxes of the caller are read by the membership of the caller, so the
        // membership is indexed by the officer as well.
        builder.HasIndex(membership => new
        {
            membership.TenantId,
            membership.UserId,
            membership.MembershipType,
        });
    }
}
