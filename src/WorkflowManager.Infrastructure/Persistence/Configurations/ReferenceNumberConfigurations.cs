using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The sequences of the reference numbers and the allocations that were made from them.
/// </summary>
/// <remarks>
/// The tables are the ones of the Correspondence Management System, and the names of them
/// are written down in the CMS itself: the platform stores them and serves them, and a
/// name of the platform is never taken by a table of the CMS.
/// </remarks>
public sealed class ReferenceNumberSequenceEntityConfiguration
    : IEntityTypeConfiguration<ReferenceNumberSequenceEntity>
{
    public void Configure(EntityTypeBuilder<ReferenceNumberSequenceEntity> builder)
    {
        builder.ToTable("ref_number_sequences");

        // The sequence belongs to a tenant: two tenants have their own numbering.
        builder.HasKey(sequence => new { sequence.TenantId, sequence.SequenceName });

        builder.Property(sequence => sequence.TenantId).HasMaxLength(128);
        builder.Property(sequence => sequence.SequenceName).HasMaxLength(64);
        builder.Property(sequence => sequence.Prefix).HasMaxLength(16);
    }
}

public sealed class ReferenceNumberAllocationEntityConfiguration
    : IEntityTypeConfiguration<ReferenceNumberAllocationEntity>
{
    public void Configure(EntityTypeBuilder<ReferenceNumberAllocationEntity> builder)
    {
        builder.ToTable("ref_number_allocations");

        // The placeholder is what makes the allocation idempotent: the same placeholder
        // is one allocation, and it can be asked for again.
        builder.HasKey(allocation => new { allocation.TenantId, allocation.DraftPlaceholder });

        builder.Property(allocation => allocation.TenantId).HasMaxLength(128);
        builder.Property(allocation => allocation.SequenceName).HasMaxLength(64);
        builder.Property(allocation => allocation.RefNumber).HasMaxLength(64);

        // A correspondence carries one reference number: a second allocation for the
        // same correspondence breaks this rule of the database, and the request that
        // breaks it is refused as a conflict.
        builder.HasIndex(allocation => new { allocation.TenantId, allocation.CorrespondenceId })
            .IsUnique();
    }
}

/// <summary>
/// The store of the idempotency of the reference-number allocations of the CMS.
/// </summary>
/// <remarks>
/// The deduplication is scoped to <c>(tenant_id, request_key)</c> (CMS-P1-TS-001 §1.2):
/// the same tenant and the same key is one request, and a request that is retried answers
/// with the allocation that was made the first time. The row is appended and never
/// changed - an allocation that was made is made once - so the table carries no update
/// path.
/// </remarks>
public sealed class RefNumberIdempotencyEntityConfiguration
    : IEntityTypeConfiguration<RefNumberIdempotencyEntity>
{
    /// <summary>The longest key of the request the table carries.</summary>
    public const int MaxRequestKeyLength = 128;

    public void Configure(EntityTypeBuilder<RefNumberIdempotencyEntity> builder)
    {
        builder.ToTable("ref_number_idempotency");

        // The tenant and the key of the request are what makes the allocation
        // idempotent: the same tenant and the same key is one request, and it can be
        // asked for again. Two tenants that happen to use the same key are two requests.
        builder.HasKey(idempotency => new { idempotency.TenantId, idempotency.RequestKey });

        builder.Property(idempotency => idempotency.TenantId).HasMaxLength(128);
        builder.Property(idempotency => idempotency.RequestKey).HasMaxLength(MaxRequestKeyLength);
        builder.Property(idempotency => idempotency.SequenceName).HasMaxLength(64);
        builder.Property(idempotency => idempotency.RefNumber).HasMaxLength(64);
    }
}
