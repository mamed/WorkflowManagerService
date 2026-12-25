using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The row that was read is tracked, so the changes of the aggregate are written on it
/// when the unit of work commits. The store never commits: the item and the record of
/// its movement land in one transaction.
/// </remarks>
public sealed class CorrespondenceRepository(WorkflowManagerDbContext context) : ICorrespondenceRepository
{
    private readonly Dictionary<Guid, CorrespondenceEntity> _tracked = [];

    public async Task<Correspondence?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.Correspondences
            .FirstOrDefaultAsync(
                correspondence =>
                    correspondence.Id == id && correspondence.TenantId == tenantId,
                cancellationToken);

        if (entity is null)
        {
            return null;
        }

        _tracked[entity.Id] = entity;

        return entity.ToDomain();
    }

    public async Task<Correspondence?> FindByPlaceholderAsync(
        Guid draftPlaceholder,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.Correspondences
            .AsNoTracking()
            .FirstOrDefaultAsync(
                correspondence =>
                    correspondence.DraftPlaceholder == draftPlaceholder &&
                    correspondence.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task AddAsync(Correspondence correspondence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(correspondence);

        var entity = new CorrespondenceEntity();
        correspondence.ApplyTo(entity);

        _tracked[correspondence.Id] = entity;

        await context.Correspondences.AddAsync(entity, cancellationToken);
    }

    public Task SaveAsync(Correspondence correspondence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(correspondence);

        if (!_tracked.TryGetValue(correspondence.Id, out var entity))
        {
            // The item was not read through this store, so there is no row to write on:
            // a change of an item that was not read is a mistake of the caller and not a
            // fact about the data.
            throw new InvalidOperationException(
                $"The correspondence '{correspondence.Id}' was not read before it was written.");
        }

        correspondence.ApplyTo(entity);

        return Task.CompletedTask;
    }
}
