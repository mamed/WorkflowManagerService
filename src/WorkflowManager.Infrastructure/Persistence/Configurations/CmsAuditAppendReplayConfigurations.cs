using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Configurations;

/// <summary>
/// The store of the replay of the audit appends of the CMS.
/// </summary>
/// <remarks>
/// The key of the write is the key of the table: the same key is one append, and a retry
/// answers with the record the first write wrote. The row is appended and never changed -
/// a record that was written is written once - so the table carries no update path.
/// </remarks>
public sealed class CmsAuditAppendReplayEntityConfiguration
    : IEntityTypeConfiguration<CmsAuditAppendReplayEntity>
{
    /// <summary>The longest key of the write the table carries.</summary>
    public const int MaxIdempotencyKeyLength = 128;

    public void Configure(EntityTypeBuilder<CmsAuditAppendReplayEntity> builder)
    {
        builder.ToTable("cms_audit_append_replay");

        // The key of the write is what makes the append idempotent: the same key is one
        // append, and it can be asked for again.
        builder.HasKey(replay => replay.IdempotencyKey);

        builder.Property(replay => replay.IdempotencyKey).HasMaxLength(MaxIdempotencyKeyLength);
    }
}
