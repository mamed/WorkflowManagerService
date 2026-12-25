using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the links between the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the link and the record of its movement land together.
/// </remarks>
public sealed class CorrespondenceLinkRepository(WorkflowManagerDbContext context)
    : ICorrespondenceLinkRepository
{
    public async Task<CorrespondenceLink?> FindAsync(
        Guid correspondenceId,
        Guid linkedCorrespondenceId,
        CorrespondenceLinkType linkType,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var kind = linkType.ToWire();

        // The link between two items of the same matter is symmetric and stored in a
        // canonical order, so it is found from either side.
        var symmetric = linkType is CorrespondenceLinkType.Related;

        var entity = await context.CorrespondenceLinks
            .AsNoTracking()
            .Where(link =>
                link.TenantId == tenantId &&
                link.LinkType == kind &&
                ((link.CorrespondenceId == correspondenceId && link.LinkedCorrespondenceId == linkedCorrespondenceId) ||
                 (symmetric && link.CorrespondenceId == linkedCorrespondenceId && link.LinkedCorrespondenceId == correspondenceId)))
            .FirstOrDefaultAsync(cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<CorrespondenceLink>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CorrespondenceLinkType? linkType,
        CancellationToken cancellationToken)
    {
        // The name of the kind is computed before the query: a method call is not
        // translated by the query itself.
        var kind = linkType?.ToWire();

        var entities = await context.CorrespondenceLinks
            .AsNoTracking()
            .Where(link =>
                link.TenantId == tenantId &&
                (link.CorrespondenceId == correspondenceId || link.LinkedCorrespondenceId == correspondenceId))
            .Where(link => kind == null || link.LinkType == kind)
            .OrderByDescending(link => link.CreatedAtUtc)
            .ThenByDescending(link => link.Id)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlyList<CorrespondenceLink>> OutgoingAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.CorrespondenceLinks
            .AsNoTracking()
            .Where(link =>
                link.TenantId == tenantId &&
                link.CorrespondenceId == correspondenceId)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task AddAsync(CorrespondenceLink link, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);

        var entity = new CorrespondenceLinkEntity();
        link.ApplyTo(entity);

        await context.CorrespondenceLinks.AddAsync(entity, cancellationToken);
    }

    public async Task<bool> RemoveAsync(Guid id, string tenantId, CancellationToken cancellationToken)
    {
        var entity = await context.CorrespondenceLinks
            .FirstOrDefaultAsync(
                link => link.Id == id && link.TenantId == tenantId,
                cancellationToken);

        if (entity is null)
        {
            return false;
        }

        context.CorrespondenceLinks.Remove(entity);

        return true;
    }
}
