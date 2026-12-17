using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

public sealed class CheckpointRepository(WorkflowManagerDbContext context) : ICheckpointRepository
{
    public async Task<Checkpoint?> GetLatestAsync(Guid instanceId, CancellationToken cancellationToken)
    {
        var entity = await context.Checkpoints
            .AsNoTracking()
            .Where(checkpoint => checkpoint.InstanceId == instanceId)
            .OrderByDescending(checkpoint => checkpoint.Sequence)
            .FirstOrDefaultAsync(cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<Checkpoint>> ListAsync(
        Guid instanceId,
        CancellationToken cancellationToken)
    {
        var entities = await context.Checkpoints
            .AsNoTracking()
            .Where(checkpoint => checkpoint.InstanceId == instanceId)
            .OrderBy(checkpoint => checkpoint.Sequence)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public Task AddAsync(Checkpoint checkpoint, CancellationToken cancellationToken)
    {
        context.Checkpoints.Add(checkpoint.ToEntity());
        return Task.CompletedTask;
    }
}
