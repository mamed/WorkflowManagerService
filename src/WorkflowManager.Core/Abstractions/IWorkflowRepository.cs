using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores workflow definitions and instances.
/// </summary>
public interface IWorkflowRepository
{
    Task<WorkflowDefinition?> GetDefinitionAsync(Guid definitionId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the newest version of a definition key, which is the one a new instance
    /// should start from.
    /// </summary>
    Task<WorkflowDefinition?> GetLatestDefinitionByKeyAsync(
        string key,
        string tenantId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkflowDefinition>> ListDefinitionsAsync(
        string tenantId,
        CancellationToken cancellationToken);

    Task SaveDefinitionAsync(WorkflowDefinition definition, CancellationToken cancellationToken);

    Task<WorkflowInstance?> GetInstanceAsync(Guid instanceId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the instances that carry a correlation id within one tenant. The
    /// correlation id is chosen by the caller, so it is not a tenant boundary on its own.
    /// </summary>
    Task<IReadOnlyList<WorkflowInstance>> ListInstancesByCorrelationAsync(
        string tenantId,
        string correlationId,
        CancellationToken cancellationToken);

    Task SaveInstanceAsync(WorkflowInstance instance, CancellationToken cancellationToken);

    /// <summary>
    /// The workflows that passed their service level and have not been reported yet.
    /// </summary>
    Task<IReadOnlyList<WorkflowInstance>> ListOverdueAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken);
}
