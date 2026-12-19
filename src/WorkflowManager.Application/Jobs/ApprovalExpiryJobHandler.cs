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
/// </remarks>
public sealed class ApprovalExpiryJobHandler(
    IApprovalRepository approvalRepository,
    IWorkflowRepository workflowRepository,
    IWorkflowEngineAdapter engine,
    IUnitOfWork unitOfWork,
    DomainEventOutbox outbox,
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
    private async Task ExpireAsync(
        ApprovalTask task,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var instance = await workflowRepository.GetInstanceAsync(task.InstanceId, cancellationToken);

        if (instance is null)
        {
            // The workflow of the gate is gone: the gate is expired all the same. There
            // is no workflow left to route the event of the decision to, so it carries
            // no tenant.
            task.Expire(now, tenantId: string.Empty, correlationId: string.Empty);

            await approvalRepository.SaveAsync(task, cancellationToken);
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

        await approvalRepository.SaveAsync(task, cancellationToken);
        await workflowRepository.SaveInstanceAsync(instance, cancellationToken);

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
