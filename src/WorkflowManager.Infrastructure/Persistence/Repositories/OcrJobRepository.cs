using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Ocr;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the jobs of the OCR of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the job and the record of its movement land together.
/// </remarks>
public sealed class OcrJobRepository(WorkflowManagerDbContext context)
    : IOcrJobRepository
{
    public async Task<OcrJob?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.OcrJobs
            .AsNoTracking()
            .Where(job => job.Id == id && job.TenantId == tenantId)
            .FirstOrDefaultAsync(cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<OcrJob>> ListAsync(
        string tenantId,
        OcrJobStatus? status,
        CancellationToken cancellationToken)
    {
        // The name of the state is computed before the query: a method call is not
        // translated by the query itself.
        var state = status?.ToWire();

        var entities = await context.OcrJobs
            .AsNoTracking()
            .Where(job => job.TenantId == tenantId)
            .Where(job => state == null || job.Status == state)
            .OrderByDescending(job => job.CreatedAtUtc)
            .ThenByDescending(job => job.Id)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlyList<OcrJob>> ListStaleAsync(
        DateTimeOffset olderThanUtc,
        CancellationToken cancellationToken)
    {
        // The list crosses the tenants on purpose: the sweeper is the work of the
        // deployment and it closes the jobs of every tenant of the platform. Only the
        // two states that are still open are read - a job that is over is never stale.
        var entities = await context.OcrJobs
            .AsNoTracking()
            .Where(job =>
                (job.Status == OcrJobStatuses.Queued || job.Status == OcrJobStatuses.Processing) &&
                job.UpdatedAtUtc < olderThanUtc)
            .OrderBy(job => job.UpdatedAtUtc)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task AddAsync(OcrJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        var entity = new OcrJobEntity();
        job.ApplyTo(entity);

        await context.OcrJobs.AddAsync(entity, cancellationToken);
    }

    public async Task UpdateAsync(OcrJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        var entity = await context.OcrJobs
            .Where(row => row.Id == job.Id && row.TenantId == job.TenantId)
            .FirstOrDefaultAsync(cancellationToken);

        if (entity is null)
        {
            throw new InvalidOperationException(
                $"The job of the OCR '{job.Id}' was not read before it was written.");
        }

        job.ApplyTo(entity);
    }
}
