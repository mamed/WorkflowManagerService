namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// The store of the idempotency of the reference-number allocations of the CMS: the key
/// of the request and the allocation it made.
/// </summary>
/// <remarks>
/// The deduplication of the allocations is scoped to <c>(tenant_id, request_key)</c> and
/// it is retained for seven days (CMS-P1-TS-001 §1.2): the same tenant and the same key
/// always answer with the same allocation, and a request that is retried burns no second
/// number of the sequence.
/// <para>
/// The table is the one of the Correspondence Management System - the platform stores it
/// and serves it - and it is named apart in the published list of the tables, because a
/// name of the platform is never taken by a table of the CMS.
/// </para>
/// </remarks>
public sealed class RefNumberIdempotencyEntity
{
    /// <summary>The tenant the request was made for.</summary>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>The key of the request. The same tenant and the same key is one request.</summary>
    public string RequestKey { get; set; } = string.Empty;

    /// <summary>The correspondence the allocation was made for.</summary>
    public Guid CorrespondenceId { get; set; }

    /// <summary>The final reference that was allocated.</summary>
    public string RefNumber { get; set; } = string.Empty;

    /// <summary>The placeholder the draft carried before the number was allocated.</summary>
    public Guid DraftPlaceholder { get; set; }

    /// <summary>The sequence the number was taken from.</summary>
    public string SequenceName { get; set; } = string.Empty;

    /// <summary>The moment the number was allocated, in UTC.</summary>
    public DateTimeOffset AllocatedAtUtc { get; set; }

    /// <summary>The moment the row was written. The retention window is measured from it.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
}
