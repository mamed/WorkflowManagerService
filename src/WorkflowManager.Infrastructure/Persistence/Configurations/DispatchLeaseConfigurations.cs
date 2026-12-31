using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The lease of the single active dispatcher of the engine.
/// </summary>
/// <remarks>
/// The lease is keyed by the dispatch: one lease per dispatch, and the holder is the worker
/// that dispatches. The expiry is the moment the lease is free again - the holder renews it
/// with a heartbeat before this moment, and a lease that is past this moment is taken by
/// another worker.
/// </remarks>
public sealed class DispatchLeaseEntityConfiguration
    : IEntityTypeConfiguration<DispatchLeaseEntity>
{
    public void Configure(EntityTypeBuilder<DispatchLeaseEntity> builder)
    {
        builder.ToTable("dispatch_leases");

        builder.HasKey(lease => lease.LeaseKey);

        // The dispatch is named by the caller: it is the dispatch of the engine, or any
        // other dispatch a lease is taken on. It is unbounded text.
        builder.Property(lease => lease.LeaseKey).HasColumnType("text");

        builder.Property(lease => lease.Holder).IsRequired().HasColumnType("text");

        builder.Property(lease => lease.ExpiresAtUtc).IsRequired();
    }
}
