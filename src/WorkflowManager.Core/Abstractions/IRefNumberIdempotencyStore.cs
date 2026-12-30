using WorkflowManager.Core.ReferenceNumbers;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The store of the idempotency of the reference-number allocations of the CMS.
/// </summary>
/// <remarks>
/// The platform owns the authoritative sequence counter and the idempotency deduplication
/// of the allocations (CMS-P1-TS-001 §1.2): the deduplication is scoped to
/// <c>(tenant_id, request_key)</c> and it is retained for seven days. The key of the
/// request is the key of the write the caller sent, so a request that is retried - the
/// same tenant and the same key - answers with the allocation that was made the first
/// time, and no second number of the sequence is burned.
/// <para>
/// This store is the request-level deduplication. The placeholder claim
/// (<c>ref_number_allocations</c>) is the business-level guarantee underneath it: the
/// same placeholder always yields the same number, whatever the key of the request was.
/// The two agree, because the request-level store is written in the transaction of the
/// allocation it remembers.
/// </para>
/// </remarks>
public interface IRefNumberIdempotencyStore
{
    /// <summary>
    /// The allocation the key of the request already made, when it is still within the
    /// retention window; <c>null</c> when the key was never used or its allocation is
    /// older than the window.
    /// </summary>
    Task<ReferenceNumberAllocation?> TryReplayAsync(
        string tenantId,
        string requestKey,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Remembers the allocation the key of the request made, so a retry answers with it.
    /// </summary>
    Task RecordAsync(
        string tenantId,
        string requestKey,
        ReferenceNumberAllocation allocation,
        DateTimeOffset now,
        CancellationToken cancellationToken);
}
