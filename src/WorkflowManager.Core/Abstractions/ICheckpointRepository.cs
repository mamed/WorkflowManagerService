using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the checkpoints of workflow instances.
/// </summary>
public interface ICheckpointRepository
{
    Task<Checkpoint?> GetLatestAsync(Guid instanceId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the checkpoints of the instance, oldest first.
    /// </summary>
    Task<IReadOnlyList<Checkpoint>> ListAsync(
        Guid instanceId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many checkpoints the instance has, so a caller knows how many pages there are.
    /// </summary>
    Task<int> CountAsync(Guid instanceId, CancellationToken cancellationToken);

    Task AddAsync(Checkpoint checkpoint, CancellationToken cancellationToken);
}
