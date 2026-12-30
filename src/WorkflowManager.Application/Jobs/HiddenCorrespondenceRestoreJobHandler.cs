using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Jobs;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// The job that gives the hidden items back when the moment of their return has passed
/// (M4-T2).
/// </summary>
/// <remarks>
/// The hidden box is a **flag** and not a state (Annex A): an item that is hidden leaves
/// the boxes of its holder for the hidden one, and it comes back when the moment the
/// caller named has passed — or when the caller gives it back by hand.
/// <para>
/// The round restores every item on its own: an item that cannot be restored does not
/// stop the items behind it, and the round reports the failures at the end.
/// </para>
/// <para>
/// Every item of the batch is restored in a scope of its own: the write of an item that
/// fails leaves the state of the store behind it, and the items behind it are written all
/// the same.
/// </para>
/// </remarks>
public sealed class HiddenCorrespondenceRestoreJobHandler(
    ICorrespondenceRepository correspondences,
    IJobItemScopeFactory itemScopes,
    IAuditWriter auditWriter,
    IClock clock)
    : IPlatformInternalJobHandler
{
    /// <summary>How many items one round looks at.</summary>
    public const int DefaultBatchSize = 100;

    /// <summary>How many items one round looks at at most.</summary>
    public const int MaxBatchSize = 500;

    public string JobName => WorkflowJobNames.CorrespondenceHiddenRestore;

    public async Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        var expired = await correspondences.ListHiddenExpiredAsync(
            now,
            ReadBatchSize(payload),
            cancellationToken);

        var failures = new List<Exception>();

        // The round has one id, and every record of it carries it: the restorations of one
        // round are one story of the trail.
        var correlationId = Guid.NewGuid().ToString("D");

        foreach (var correspondence in expired)
        {
            try
            {
                await RestoreAsync(correspondence, now, correlationId, cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                // The item is not given back, and the items behind it are still waiting:
                // the failure is reported at the end of the round.
                failures.Add(failure);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(
                $"{failures.Count} of the {expired.Count} hidden items could not be restored.",
                failures);
        }
    }

    /// <summary>
    /// Gives one item back: the flag goes down, and the state of the item does not change.
    /// </summary>
    /// <remarks>
    /// The write of the item happens in a scope of its own. A scope carries the state of
    /// the store, so an item whose write fails would leave that state behind it and every
    /// item behind it would fail with it. A scope of its own keeps the failure of one item
    /// to that item.
    /// </remarks>
    private async Task RestoreAsync(
        Correspondence correspondence,
        DateTimeOffset now,
        string correlationId,
        CancellationToken cancellationToken)
    {
        await using var item = itemScopes.Create();

        var scopedCorrespondences = item.Resolve<ICorrespondenceRepository>();
        var unitOfWork = item.Resolve<IUnitOfWork>();

        // The item is read again in the scope of its own write: the read of the round and
        // the write of the item see different snapshots, and the write of an item that was
        // changed in the meantime is refused by the token of the row.
        var current = await scopedCorrespondences.FindAsync(
            correspondence.Id,
            correspondence.TenantId,
            cancellationToken);

        if (current is null || !current.IsHidden)
        {
            // The item is gone, or it was given back already: there is nothing to do.
            return;
        }

        if (current.HiddenUntilUtc is not { } until || until > now)
        {
            // The moment of the return moved while the round ran, or the caller hid the
            // item again without a moment: the item stays hidden.
            return;
        }

        current.Show(now);

        await scopedCorrespondences.SaveAsync(current, cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);

        // The trail says that the item was given back: the record is written after the
        // commit, so a record that says something that was rolled back is never written.
        await auditWriter.WriteAsync(
            AuditEvent.Create(
                tenantId: current.TenantId,
                correlationId: correlationId,
                action: "correspondence.restored",
                resourceType: "Correspondence",
                resourceId: current.Id.ToString(),
                outcome: AuditOutcome.Succeeded,
                timestampUtc: now,
                actorUserId: null,
                metadata: new Dictionary<string, string>(StringComparer.Ordinal)),
            cancellationToken);
    }

    private static int ReadBatchSize(IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue("batchSize", out var value)
            && int.TryParse(value, out var batchSize)
            && batchSize > 0)
        {
            return Math.Min(batchSize, MaxBatchSize);
        }

        return DefaultBatchSize;
    }
}
