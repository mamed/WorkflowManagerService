using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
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
/// </remarks>
public sealed class ApprovalExpiryJobHandler(
    IApprovalRepository approvalRepository,
    IWorkflowRepository workflowRepository,
    IWorkflowEngineAdapter engine,
    IUnitOfWork unitOfWork,
    DomainEventOutbox outbox,
    IClock clock)
    : IWorkflowJobHandler
{
    /// <summary>How many gates one round looks at.</summary>
    public const int DefaultBatchSize = 100;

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

        foreach (var task in expired)
        {
            var instance = await workflowRepository.GetInstanceAsync(task.InstanceId, cancellationToken);

            if (instance is null)
            {
                // The workflow of the gate is gone: the gate is expired all the same. There
                // is no workflow left to route the event of the decision to, so it carries
                // no tenant.
                task.Expire(now, tenantId: string.Empty, correlationId: string.Empty);

                await approvalRepository.SaveAsync(task, cancellationToken);
                continue;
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

            // The workflow of the engine waits for a step that will never come.
            await engine.CancelAsync(instance, reason, cancellationToken);

            await outbox.PublishAsync(task, instance.TenantId, instance.CorrelationId, now, cancellationToken);
            await outbox.PublishAsync(instance, instance.TenantId, instance.CorrelationId, now, cancellationToken);

            await approvalRepository.SaveAsync(task, cancellationToken);
            await workflowRepository.SaveInstanceAsync(instance, cancellationToken);
        }

        // A background job has no request pipeline around it: the job commits its own
        // work.
        await unitOfWork.CommitAsync(cancellationToken);
    }

    private static int ReadBatchSize(IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue("batchSize", out var value)
            && int.TryParse(value, out var batchSize)
            && batchSize > 0)
        {
            return batchSize;
        }

        return DefaultBatchSize;
    }
}
