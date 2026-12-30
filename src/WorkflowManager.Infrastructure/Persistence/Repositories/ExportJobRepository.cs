using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Exports;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the export jobs of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one transaction,
/// so the job and the record of its movement land together.
/// </remarks>
public sealed class ExportJobRepository(WorkflowManagerDbContext context)
    : IExportJobRepository
{
    public async Task<ExportJob?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.ExportJobs
            .AsNoTracking()
            .Where(job => job.Id == id && job.TenantId == tenantId)
            .FirstOrDefaultAsync(cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<ExportJob>> ListAsync(
        string tenantId,
        ExportJobStatus? status,
        CancellationToken cancellationToken)
    {
        // The name of the state is computed before the query: a method call is not
        // translated by the query itself.
        var state = status?.ToWire();

        var entities = await context.ExportJobs
            .AsNoTracking()
            .Where(job => job.TenantId == tenantId)
            .Where(job => state == null || job.Status == state)
            .OrderByDescending(job => job.CreatedAtUtc)
            .ThenByDescending(job => job.Id)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task AddAsync(ExportJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        var entity = new ExportJobEntity();
        job.ApplyTo(entity);

        await context.ExportJobs.AddAsync(entity, cancellationToken);
    }

    public async Task UpdateAsync(ExportJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        var entity = await context.ExportJobs
            .Where(row => row.Id == job.Id && row.TenantId == job.TenantId)
            .FirstOrDefaultAsync(cancellationToken);

        if (entity is null)
        {
            throw new InvalidOperationException(
                $"The export job '{job.Id}' was not read before it was written.");
        }

        job.ApplyTo(entity);
    }
}
