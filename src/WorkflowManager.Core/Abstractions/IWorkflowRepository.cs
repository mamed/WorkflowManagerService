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

    /// <summary>
    /// One page of the definitions of the tenant. The page is read from the store, not
    /// from a list that was loaded and cut afterwards.
    /// </summary>
    Task<IReadOnlyList<WorkflowDefinition>> ListDefinitionsAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many definitions the tenant has, so a caller knows how many pages there are.
    /// </summary>
    Task<int> CountDefinitionsAsync(string tenantId, CancellationToken cancellationToken);

    Task SaveDefinitionAsync(WorkflowDefinition definition, CancellationToken cancellationToken);

    Task<WorkflowInstance?> GetInstanceAsync(Guid instanceId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns one page of the instances that carry a correlation id within one tenant.
    /// The correlation id is chosen by the caller, so it is not a tenant boundary on its
    /// own.
    /// </summary>
    Task<IReadOnlyList<WorkflowInstance>> ListInstancesByCorrelationAsync(
        string tenantId,
        string correlationId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many instances carry the correlation id within the tenant.
    /// </summary>
    Task<int> CountInstancesByCorrelationAsync(
        string tenantId,
        string correlationId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns one page of the instances of the tenant.
    /// </summary>
    /// <remarks>
    /// The tenant is the boundary of the list: a caller of another tenant sees nothing.
    /// The page is the one the caller asked for, and the newest instances come first —
    /// the list that a caller reads is the list of the work that is running.
    /// </remarks>
    /// <param name="tenantId">The tenant the instances belong to.</param>
    /// <param name="page">The page of the list.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<IReadOnlyList<WorkflowInstance>> ListInstancesByTenantAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many instances the tenant has.
    /// </summary>
    /// <param name="tenantId">The tenant the instances belong to.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<int> CountInstancesByTenantAsync(string tenantId, CancellationToken cancellationToken);

    Task SaveInstanceAsync(WorkflowInstance instance, CancellationToken cancellationToken);

    /// <summary>
    /// The workflows that passed their service level and have not been reported yet.
    /// </summary>
    Task<IReadOnlyList<WorkflowInstance>> ListOverdueAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken);

    /// <summary>
    /// The workflows whose drive of the engine is still open.
    /// </summary>
    /// <remarks>
    /// The platform commits its decision first and drives the engine afterwards: a drive
    /// that failed left the platform committed and the engine behind, and the job that
    /// drives the engine again finds its work here.
    /// </remarks>
    Task<IReadOnlyList<WorkflowInstance>> ListWithPendingDriveAsync(
        int batchSize,
        CancellationToken cancellationToken);
}
