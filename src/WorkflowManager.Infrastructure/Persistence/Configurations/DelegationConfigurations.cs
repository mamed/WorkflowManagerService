using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The delegations of the officers of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System, and the names of the
/// tables of the CMS are written down in the CMS itself: the platform stores them and
/// serves them, and a name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class DelegationEntityConfiguration : IEntityTypeConfiguration<DelegationEntity>
{
    public void Configure(EntityTypeBuilder<DelegationEntity> builder)
    {
        builder.ToTable("delegations");

        // The identity of a delegation is scoped by the tenant, like every other
        // identity of the platform: two tenants may hold a delegation of the same
        // identifier.
        builder.HasKey(delegation => new { delegation.Id, delegation.TenantId });

        builder.Property(delegation => delegation.TenantId).HasMaxLength(128);
        builder.Property(delegation => delegation.DelegatorUserId).HasMaxLength(128);
        builder.Property(delegation => delegation.DelegateUserId).HasMaxLength(128);
        builder.Property(delegation => delegation.RefusalReason).HasMaxLength(256);

        // The delegations are read in both directions - the ones the caller gives and
        // the ones the caller receives - so both ends are indexed.
        builder.HasIndex(delegation => new { delegation.TenantId, delegation.DelegatorUserId });
        builder.HasIndex(delegation => new { delegation.TenantId, delegation.DelegateUserId });

        // The pair of the two officers is read as one — the delegations of a pair are
        // read together — so the pair is indexed as well. The index is not unique: the
        // same officer may delegate to the same colleague again in another window, and
        // the evaluation refuses the overlap rather than the history.
        builder.HasIndex(delegation => new
        {
            delegation.TenantId,
            delegation.DelegatorUserId,
            delegation.DelegateUserId,
        });
    }
}
