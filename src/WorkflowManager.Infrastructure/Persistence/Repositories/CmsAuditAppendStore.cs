using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Appends an audit record on behalf of the backend-for-frontend, and makes the append
/// idempotent.
/// </summary>
/// <remarks>
/// The append is two writes that share the transaction of the request: the key of the
/// write is <strong>claimed</strong>, and the record is <strong>appended</strong>. A retry
/// of an append that already went through finds the claim that is already there and it
/// answers with the record that is there, so a record that was written is written once.
/// <para>
/// The record is appended in the transaction of the request and not on the connection of
/// the audit writer, because the claim and the record are one fact: a claim without its
/// record would answer a retry with an id that names no record, and a record without its
/// claim would be written twice by a retry.
/// </para>
/// </remarks>
public sealed class CmsAuditAppendStore(WorkflowManagerDbContext context, IClock clock)
    : ICmsAuditAppendStore
{
    public async Task<CmsAuditAppendResult> AppendAsync(
        AuditEvent auditEvent,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);

        var now = clock.UtcNow;

        // The key of the write is claimed: the same key is one append. The claim is made
        // with the record it wrote, so nobody ever reads a claim without its record.
        var claimed = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "workflow_mgr"."cms_audit_append_replay"
                ("IdempotencyKey", "EventId", "CreatedAtUtc")
            VALUES ({idempotencyKey}, {auditEvent.EventId}, {now})
            ON CONFLICT ("IdempotencyKey") DO NOTHING
            """,
            cancellationToken);

        if (claimed == 0)
        {
            // The key is spent: a write of the same key already wrote a record. The
            // append answers with that record and writes no second one.
            return await ReplayAsync(idempotencyKey, cancellationToken);
        }

        // The first write of this key: the record is appended in the transaction of the
        // request, so the claim and the record are written together or not at all.
        context.AuditEvents.Add(auditEvent.ToEntity());

        return new CmsAuditAppendResult(auditEvent.EventId, Replayed: false);
    }

    /// <summary>
    /// Gives back the record a write of the same key already wrote.
    /// </summary>
    private async Task<CmsAuditAppendResult> ReplayAsync(
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var stored = await context.CmsAuditAppendReplays
            .AsNoTracking()
            .FirstOrDefaultAsync(
                replay => replay.IdempotencyKey == idempotencyKey,
                cancellationToken);

        if (stored is null)
        {
            // The claim is not there: the row was removed after it was read, which the
            // platform never does. The append is refused rather than answered with a
            // record that belongs to nobody.
            throw new InvalidOperationException(
                $"The append of the key {idempotencyKey} carries no record.");
        }

        return new CmsAuditAppendResult(stored.EventId, Replayed: true);
    }
}
