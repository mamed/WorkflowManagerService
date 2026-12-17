using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the checkpoints of workflow instances.
/// </summary>
public interface ICheckpointRepository
{
    Task<Checkpoint?> GetLatestAsync(Guid instanceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Checkpoint>> ListAsync(Guid instanceId, CancellationToken cancellationToken);

    Task AddAsync(Checkpoint checkpoint, CancellationToken cancellationToken);
}
