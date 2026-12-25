using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The transfers of the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The tables are the ones of the Correspondence Management System, and the names of the
/// tables of the CMS are written down in the CMS itself: the platform stores them and
/// serves them, and a name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class TransferEntityConfiguration : IEntityTypeConfiguration<TransferEntity>
{
    public void Configure(EntityTypeBuilder<TransferEntity> builder)
    {
        builder.ToTable("transfers");

        // The identity of a transfer is scoped by the tenant, like every other identity
        // of the platform: two tenants may hold a transfer of the same identifier.
        builder.HasKey(transfer => new { transfer.Id, transfer.TenantId });

        builder.Property(transfer => transfer.TenantId).HasMaxLength(128);
        builder.Property(transfer => transfer.Kind).HasMaxLength(32);
        builder.Property(transfer => transfer.FromUserId).HasMaxLength(128);
        builder.Property(transfer => transfer.ToUserId).HasMaxLength(128);
        builder.Property(transfer => transfer.Reason).HasMaxLength(500);

        // The transfers of an item are read with the item, so they are indexed by it.
        builder.HasIndex(transfer => new { transfer.TenantId, transfer.CorrespondenceId });
    }
}
