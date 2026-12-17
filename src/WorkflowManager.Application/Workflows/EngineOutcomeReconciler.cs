using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Brings the platform's instance in line with the engine.
///
/// The engine decides whether a workflow runs on or ends; the platform follows it. Without
/// this the platform keeps a finished workflow running in its own tables, and every read of
/// the instance - the console, the status endpoint, the mobile snapshot - reports a
/// workflow that is over as if it were still going on.
/// </summary>
public sealed class EngineOutcomeReconciler(
    IWorkflowEngineAdapter engine,
    IWorkflowRepository repository,
    DomainEventOutbox outbox,
    IClock clock)
{
    /// <summary>
    /// Reads the outcome of the engine and applies it to the instance.
    /// </summary>
    public async Task ReconcileAsync(WorkflowInstance instance, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);

        var engineInstanceId = instance.EngineInstanceId;

        if (string.IsNullOrWhiteSpace(engineInstanceId))
        {
            return;
        }

        var outcome = await engine.GetExecutionStatusAsync(engineInstanceId, cancellationToken);

        instance.ApplyEngineOutcome(outcome, clock.UtcNow);

        // The transition raised its own events; they go out with the state change.
        await outbox.PublishAsync(
            instance,
            instance.TenantId,
            instance.CorrelationId,
            clock.UtcNow,
            cancellationToken);

        await repository.SaveInstanceAsync(instance, cancellationToken);
    }
}
