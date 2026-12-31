using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.ReferenceNumbers;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Makes the reference-number allocations of the CMS idempotent at the request level.
/// </summary>
/// <remarks>
/// The deduplication is scoped to <c>(tenant_id, request_key)</c> and it is retained for
/// seven days (CMS-P1-TS-001 §1.2): the same tenant and the same key always answer with
/// the allocation that was made the first time, so a request that is retried burns no
/// second number of the sequence.
/// <para>
/// The row is written in the transaction of the allocation it remembers, so the
/// request-level store and the placeholder claim underneath it agree: a key that is
/// replayed names an allocation that the placeholder claim also yields. The row is
/// appended and never changed - an allocation that was made is made once.
/// </para>
/// </remarks>
public sealed class RefNumberIdempotencyStore(WorkflowManagerDbContext context)
    : IRefNumberIdempotencyStore
{
    /// <summary>
    /// How long an allocation is remembered for a key of the request. The deduplication of
    /// the platform is retained for seven days (CMS-P1-TS-001 §1.2).
    /// </summary>
    public static readonly TimeSpan RetentionWindow = TimeSpan.FromDays(7);

    /// <inheritdoc />
    public async Task<ReferenceNumberAllocation?> TryReplayAsync(
        string tenantId,
        string requestKey,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new ArgumentException("A tenant is required.", nameof(tenantId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(requestKey);

        var stored = await context.RefNumberIdempotencies
            .AsNoTracking()
            .FirstOrDefaultAsync(
                idempotency =>
                    idempotency.TenantId == tenantId &&
                    idempotency.RequestKey == requestKey,
                cancellationToken);

        if (stored is null)
        {
            // The key was never used: the request is the first one of its key.
            return null;
        }

        if (now - stored.CreatedAtUtc > RetentionWindow)
        {
            // The allocation is older than the retention window: the request-level
            // deduplication does not answer with it any more. The placeholder claim
            // underneath still yields the same number, so a retry is answered with the
            // number that was made - the window is a retention policy and not a change of
            // the number.
            return null;
        }

        return new ReferenceNumberAllocation
        {
            TenantId = stored.TenantId,
            CorrespondenceId = stored.CorrespondenceId,
            DraftPlaceholder = stored.DraftPlaceholder,
            RefNumber = stored.RefNumber,
            SequenceName = stored.SequenceName,
            AllocatedAtUtc = stored.AllocatedAtUtc,
        };
    }

    /// <inheritdoc />
    public async Task RecordAsync(
        string tenantId,
        string requestKey,
        ReferenceNumberAllocation allocation,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(allocation);

        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new ArgumentException("A tenant is required.", nameof(tenantId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(requestKey);

        // The row is written with the allocation it remembers, so nobody ever reads a key
        // without its allocation. A key that is written twice - two requests that race for
        // the same key - keeps the first row, because the insert does nothing on conflict.
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "workflow_mgr"."ref_number_idempotency"
                ("TenantId", "RequestKey", "CorrespondenceId", "RefNumber", "DraftPlaceholder", "SequenceName", "AllocatedAtUtc", "CreatedAtUtc")
            VALUES ({tenantId}, {requestKey}, {allocation.CorrespondenceId}, {allocation.RefNumber}, {allocation.DraftPlaceholder}, {allocation.SequenceName}, {allocation.AllocatedAtUtc}, {now})
            ON CONFLICT ("TenantId", "RequestKey") DO NOTHING
            """,
            cancellationToken);
    }
}
