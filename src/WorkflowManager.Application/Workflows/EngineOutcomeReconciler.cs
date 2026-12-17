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
    IWorkflowRepository repository,
    DomainEventOutbox outbox,
    IClock clock)
{
    /// <summary>
    /// Applies the outcome of the engine to the instance and writes the change.
    /// </summary>
    public async Task ApplyAsync(
        WorkflowInstance instance,
        EngineOutcome outcome,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(outcome);

        // One reading of the clock: the event and the row carry the same moment.
        var now = clock.UtcNow;

        instance.ApplyEngineOutcome(outcome, now);

        // The transition raised its own events; they go out with the state change.
        await outbox.PublishAsync(
            instance,
            instance.TenantId,
            instance.CorrelationId,
            now,
            cancellationToken);

        await repository.SaveInstanceAsync(instance, cancellationToken);
    }
}
