namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// The store of the replay of the audit appends of the CMS: the key of a write and the
/// record it wrote.
/// </summary>
/// <remarks>
/// The trail is appended and never changed, so an append that is retried must not write a
/// second record. The key of the write is what tells the two apart, and this row is the
/// one that remembers it: the same key always answers with the same record, and a record
/// that was written is written once.
/// <para>
/// The table is the one of the Correspondence Management System - the platform stores it
/// and serves it - and it is named apart in the published list of the tables, because a
/// name of the platform is never taken by a table of the CMS.
/// </para>
/// </remarks>
public sealed class CmsAuditAppendReplayEntity
{
    /// <summary>The key of the write. The same key is one append.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>The record the write wrote. A retry answers with this id.</summary>
    public Guid EventId { get; set; }

    /// <summary>The moment the write was made.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
}
