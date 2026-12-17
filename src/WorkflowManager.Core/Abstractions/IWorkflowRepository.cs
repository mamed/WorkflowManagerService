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

    Task<IReadOnlyList<WorkflowInstance>> ListInstancesByCorrelationAsync(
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
