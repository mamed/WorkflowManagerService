using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// The job that ends the gates that waited for their deadline.
/// </summary>
/// <remarks>
/// A gate carries a deadline, and a gate past its deadline cannot be decided any more.
/// The workflow that waits for it has to end: it waits for a decision that will never
/// come. The gate is expired, the workflow fails with the reason, and the workflow of the
/// engine is stopped.
///
/// Every gate is ended on its own: a gate that cannot be expired does not stop the gates
/// behind it, and the round reports the failures at the end.
///
/// Every gate of the batch is ended in a scope of its own: the write of a gate that fails
/// leaves the state of the store behind it, and the gates behind it are written all the
/// same.
/// </remarks>
public sealed class ApprovalExpiryJobHandler(
    IApprovalRepository approvalRepository,
    IJobItemScopeFactory itemScopes,
    IClock clock)
    : IPlatformInternalJobHandler
{
    /// <summary>How many gates one round looks at.</summary>
    public const int DefaultBatchSize = 100;

    /// <summary>How many gates one round looks at at most.</summary>
    public const int MaxBatchSize = 500;

    public string JobName => WorkflowJobNames.ApprovalExpiry;

    public async Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        var expired = await approvalRepository.ListExpiredAsync(
            now,
            ReadBatchSize(payload),
            cancellationToken);

        var failures = new List<Exception>();

        foreach (var task in expired)
        {
            try
            {
                await ExpireAsync(task, now, cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                // The gate is not expired, and the gates behind it are still expired: the
                // failure is reported at the end of the round.
                failures.Add(failure);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(
                $"{failures.Count} of the {expired.Count} gates could not be expired.",
                failures);
        }
    }

    /// <summary>
    /// Ends one gate: the gate is expired, the workflow that waits for it fails, and the
    /// workflow of the engine is stopped.
    /// </summary>
    /// <remarks>
    /// The write of the gate happens in a scope of its own. A scope carries the state of
    /// the store, so a gate whose write fails would leave that state behind it and every
    /// gate behind it would fail with it. A scope of its own keeps the failure of one gate
    /// to that gate.
    ///
    /// The list of the round is read in the scope of the round and the write of the gate
    /// in the scope of the gate: the two see different snapshots, and the write of a gate
    /// that was decided in the meantime is refused by the token of the row.
    /// </remarks>
    private async Task ExpireAsync(
        ApprovalTask task,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var item = itemScopes.Create();

        var scopedApprovals = item.Resolve<IApprovalRepository>();
        var scopedWorkflows = item.Resolve<IWorkflowRepository>();
        var engine = item.Resolve<IWorkflowEngineAdapter>();
        var outbox = item.Resolve<DomainEventOutbox>();
        var unitOfWork = item.Resolve<IUnitOfWork>();

        var instance = await scopedWorkflows.GetInstanceAsync(task.InstanceId, cancellationToken);

        if (instance is null)
        {
            // The workflow of the gate is gone: the gate is expired all the same. There
            // is no workflow left to route the event of the decision to, so it carries
            // no tenant.
            task.Expire(now, tenantId: string.Empty, correlationId: string.Empty);

            await scopedApprovals.SaveAsync(task, cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);

            return;
        }

        task.Expire(
            now,
            tenantId: instance.TenantId,
            correlationId: instance.CorrelationId);

        var reason = $"The approval of the step {task.StepKey} was not given before its deadline.";

        if (instance.Status == WorkflowStatus.WaitingForApproval)
        {
            instance.Fail(reason, now);
        }

        await outbox.PublishAsync(task, instance.TenantId, instance.CorrelationId, now, cancellationToken);
        await outbox.PublishAsync(instance, instance.TenantId, instance.CorrelationId, now, cancellationToken);

        await scopedApprovals.SaveAsync(task, cancellationToken);
        await scopedWorkflows.SaveInstanceAsync(instance, cancellationToken);

        // The expiration and the event are written before the engine is touched. Stopping
        // the workflow of the engine is best effort: a failure there must not undo the
        // expiration of the gate, and the workflow of the engine waits for a step that
        // will never come.
        await unitOfWork.CommitAsync(cancellationToken);

        await engine.CancelAsync(instance, reason, cancellationToken);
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
