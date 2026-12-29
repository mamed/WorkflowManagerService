using WorkflowManager.Core.Auditing;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Appends an audit record on behalf of the backend-for-frontend, and makes the append
/// idempotent.
/// </summary>
/// <remarks>
/// The trail is appended and never changed, so a record that was written is written once:
/// a retry of an append that already went through answers with the record that is there
/// and it does not write a second one. The key of the write is what tells the two apart,
/// and the store of the replay is the one that remembers it.
/// </remarks>
public interface ICmsAuditAppendStore
{
    /// <summary>
    /// Appends the record, or answers with the record a write of the same key already
    /// wrote.
    /// </summary>
    /// <param name="auditEvent">The record to append. Its id is the id the first write gave it.</param>
    /// <param name="idempotencyKey">The key of the write. The same key is one append.</param>
    /// <param name="cancellationToken">The token of the request.</param>
    Task<CmsAuditAppendResult> AppendAsync(
        AuditEvent auditEvent,
        string idempotencyKey,
        CancellationToken cancellationToken);
}

/// <summary>
/// The outcome of an append: the id of the record, and whether the write was a replay of
/// one that already went through.
/// </summary>
/// <param name="EventId">The id of the audit record. A replay carries the id of the record that is there.</param>
/// <param name="Replayed">True when the key was already spent and no second record was written.</param>
public sealed record CmsAuditAppendResult(Guid EventId, bool Replayed);
