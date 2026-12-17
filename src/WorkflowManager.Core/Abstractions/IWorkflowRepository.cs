using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores workflow definitions and instances.
/// </summary>
public interface IWorkflowRepository
{
    Task<WorkflowDefinition?> GetDefinitionAsync(Guid definitionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkflowDefinition>> ListDefinitionsAsync(
        string tenantId,
        CancellationToken cancellationToken);

    Task SaveDefinitionAsync(WorkflowDefinition definition, CancellationToken cancellationToken);

    Task<WorkflowInstance?> GetInstanceAsync(Guid instanceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkflowInstance>> ListInstancesByCorrelationAsync(
        string correlationId,
        CancellationToken cancellationToken);

    Task SaveInstanceAsync(WorkflowInstance instance, CancellationToken cancellationToken);
}
