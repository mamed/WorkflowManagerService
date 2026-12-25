using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Ocr;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the pages that were read from an attachment.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the pages of a job and the state of the job land together.
/// </remarks>
public sealed class OcrPageRepository(WorkflowManagerDbContext context)
    : IOcrPageRepository
{
    public async Task<IReadOnlyList<OcrPage>> ListAsync(
        Guid ocrJobId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.OcrPages
            .AsNoTracking()
            .Where(page =>
                page.OcrJobId == ocrJobId &&
                page.TenantId == tenantId)
            .OrderBy(page => page.PageNo)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task UpsertAsync(OcrPage page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);

        // The write is an upsert on (ocr_job_id, page_no): the same job may be relayed
        // again, and the pages are then replaced rather than duplicated.
        var entity = await context.OcrPages
            .Where(row =>
                row.OcrJobId == page.OcrJobId &&
                row.PageNo == page.PageNo &&
                row.TenantId == page.TenantId)
            .FirstOrDefaultAsync(cancellationToken);

        if (entity is null)
        {
            entity = new OcrPageEntity();
            page.ApplyTo(entity);

            await context.OcrPages.AddAsync(entity, cancellationToken);

            return;
        }

        page.ApplyTo(entity);
    }
}
