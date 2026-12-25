using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Ai;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the links between the runs of the AI and the items they were made for.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the run and the record of its movement land together.
/// </remarks>
public sealed class AiRunRepository(WorkflowManagerDbContext context)
    : IAiRunRepository
{
    public async Task<AiRun?> FindAsync(
        string runId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.AiRuns
            .AsNoTracking()
            .Where(run => run.RunId == runId && run.TenantId == tenantId)
            .FirstOrDefaultAsync(cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<AiRun>> ListAsync(
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.AiRuns
            .AsNoTracking()
            .Where(run => run.TenantId == tenantId)
            .OrderByDescending(run => run.CreatedAtUtc)
            .ThenByDescending(run => run.RunId)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task AddAsync(AiRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);

        var entity = new AiRunEntity();
        run.ApplyTo(entity);

        await context.AiRuns.AddAsync(entity, cancellationToken);
    }

    public async Task UpdateAsync(AiRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);

        var entity = await context.AiRuns
            .Where(row => row.RunId == run.RunId && row.TenantId == run.TenantId)
            .FirstOrDefaultAsync(cancellationToken);

        if (entity is null)
        {
            throw new InvalidOperationException(
                $"The run of the AI '{run.RunId}' was not read before it was written.");
        }

        run.ApplyTo(entity);
    }
}
