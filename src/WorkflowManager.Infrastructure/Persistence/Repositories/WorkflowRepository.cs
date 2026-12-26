using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores workflow definitions and instances.
/// </summary>
/// <remarks>
/// The state of an aggregate is copied into the row when the aggregate is saved, so an
/// aggregate has to be changed before it is saved, not after. The rows are not written
/// here: the unit of work commits the whole request in one transaction.
/// </remarks>
public sealed class WorkflowRepository(WorkflowManagerDbContext context) : IWorkflowRepository
{
    public async Task<WorkflowDefinition?> GetDefinitionAsync(
        Guid definitionId,
        CancellationToken cancellationToken)
    {
        var entity = await context.WorkflowDefinitions
            .AsNoTracking()
            .FirstOrDefaultAsync(definition => definition.Id == definitionId, cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<WorkflowDefinition?> GetLatestDefinitionByKeyAsync(
        string key,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.WorkflowDefinitions
            .AsNoTracking()
            .Where(definition => definition.Key == key && definition.TenantId == tenantId)
            .OrderByDescending(definition => definition.Version)
            .FirstOrDefaultAsync(cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<WorkflowDefinition>> ListDefinitionsAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The page is read from the store: the definitions carry the payload of the
        // workflow, and a list that was loaded and cut afterwards would carry every
        // payload of the tenant through the memory of the service.
        var entities = await context.WorkflowDefinitions
            .AsNoTracking()
            .Where(definition => definition.TenantId == tenantId)
            .OrderBy(definition => definition.Key)
            .ThenBy(definition => definition.Version)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public Task<int> CountDefinitionsAsync(string tenantId, CancellationToken cancellationToken) =>
        context.WorkflowDefinitions
            .AsNoTracking()
            .CountAsync(definition => definition.TenantId == tenantId, cancellationToken);

    public async Task SaveDefinitionAsync(WorkflowDefinition definition, CancellationToken cancellationToken)
    {
        // The tracked row comes first: a definition that was added in this unit of work is
        // not in the database yet, so the query alone would add it a second time.
        var entity = context.WorkflowDefinitions.Local.FirstOrDefault(stored => stored.Id == definition.Id)
            ?? await context.WorkflowDefinitions
                .FirstOrDefaultAsync(stored => stored.Id == definition.Id, cancellationToken);

        if (entity is null)
        {
            context.WorkflowDefinitions.Add(definition.ToEntity());
            return;
        }

        var entry = context.Entry(entity);
        var token = entity.RowVersion;

        entry.CurrentValues.SetValues(definition.ToEntity());

        // The aggregate carries the token of the row it was loaded with. When the row was
        // changed by another request in the meantime, the write is compared against the
        // token of the aggregate: the database changes no row and refuses the write.
        // Two callers that read the same draft and write it at the same time are both
        // refused, and the second one does not overwrite the change of the first one.
        if (definition.RowVersion != token)
        {
            entry.Property(stored => stored.RowVersion).OriginalValue = definition.RowVersion;
        }

        // The token advances with every write, so the next request finds a row it cannot
        // write. The aggregate learns the new token: the write that follows in this
        // request is not a write that lost the race.
        entity.RowVersion = token + 1;
        definition.AcceptRowVersion(token + 1);
    }

    public async Task<WorkflowInstance?> GetInstanceAsync(
        Guid instanceId,
        CancellationToken cancellationToken)
    {
        // The row is tracked: the token of the row is what catches a write that lost the
        // race against another request.
        var entity = await context.WorkflowInstances
            .FirstOrDefaultAsync(instance => instance.Id == instanceId, cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<WorkflowInstance>> ListInstancesByCorrelationAsync(
        string tenantId,
        string correlationId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var entities = await context.WorkflowInstances
            .AsNoTracking()
            .Where(instance => instance.CorrelationId == correlationId && instance.TenantId == tenantId)
            // The two lists of the instances order the same way: the newest first. A
            // list that is paged and that changes its order between two pages is a list
            // that cannot be paged.
            .OrderByDescending(instance => instance.CreatedAtUtc)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlyList<WorkflowInstance>> ListInstancesByTenantAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var entities = await context.WorkflowInstances
            .AsNoTracking()
            .Where(instance => instance.TenantId == tenantId)
            .OrderByDescending(instance => instance.CreatedAtUtc)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public Task<int> CountInstancesByTenantAsync(
        string tenantId,
        CancellationToken cancellationToken) =>
        context.WorkflowInstances
            .AsNoTracking()
            .CountAsync(instance => instance.TenantId == tenantId, cancellationToken);

    public Task<int> CountInstancesByCorrelationAsync(
        string tenantId,
        string correlationId,
        CancellationToken cancellationToken) =>
        context.WorkflowInstances
            .AsNoTracking()
            .CountAsync(
                instance => instance.CorrelationId == correlationId && instance.TenantId == tenantId,
                cancellationToken);

    public async Task<IReadOnlyList<WorkflowInstance>> ListOverdueAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        // The workflows that are due and have not been reported: the check of the service
        // level runs again and again, and nobody wants the same alert twice.
        var entities = await context.WorkflowInstances
            .AsNoTracking()
            .Where(instance =>
                instance.DueAtUtc != null
                && instance.DueAtUtc <= now
                && instance.OverdueReportedAtUtc == null
                && instance.Status != nameof(WorkflowStatus.Completed)
                && instance.Status != nameof(WorkflowStatus.Failed)
                && instance.Status != nameof(WorkflowStatus.Cancelled))
            .OrderBy(instance => instance.DueAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlyList<WorkflowInstance>> ListWithPendingDriveAsync(
        int batchSize,
        CancellationToken cancellationToken)
    {
        // The workflows whose drive of the engine is still open: the platform committed
        // its decision and the engine did not do what it was asked for. Ordered by the
        // drive's request time so the oldest drive is always processed first.
        var entities = await context.WorkflowInstances
            .AsNoTracking()
            .Where(instance => instance.PendingDrive != null)
            .OrderBy(instance => instance.PendingDriveRequestedAtUtc)
            .ThenBy(instance => instance.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task SaveInstanceAsync(WorkflowInstance instance, CancellationToken cancellationToken)
    {
        // The tracked row comes first: an instance that was added in this unit of work is
        // not in the database yet, so the query alone would add it a second time.
        var entity = context.WorkflowInstances.Local.FirstOrDefault(stored => stored.Id == instance.Id)
            ?? await context.WorkflowInstances
                .FirstOrDefaultAsync(stored => stored.Id == instance.Id, cancellationToken);

        if (entity is null)
        {
            context.WorkflowInstances.Add(instance.ToEntity());
            return;
        }

        var entry = context.Entry(entity);
        var token = entity.RowVersion;

        entry.CurrentValues.SetValues(instance.ToEntity());

        if (entry.State == EntityState.Added)
        {
            // A row that was added in this unit of work is not in the database yet: it has
            // no token to be compared against.
            entity.RowVersion = instance.RowVersion;
            return;
        }

        // The aggregate carries the token of the row it was loaded with. When the row was
        // changed by another request in the meantime, the write is compared against the
        // token of the aggregate: the database changes no row and refuses the write.
        // An aggregate that was loaded without the row - a workflow of the batch of the
        // service level, for example - carries the token of the moment it was read, so a
        // write that lost the race against another request is refused as well.
        if (instance.RowVersion != token)
        {
            entry.Property(stored => stored.RowVersion).OriginalValue = instance.RowVersion;
        }

        // The token advances with every write, so the next request finds a row it cannot
        // write. The aggregate learns the new token: the write that follows in this
        // request is not a write that lost the race.
        entity.RowVersion = token + 1;
        instance.AcceptRowVersion(token + 1);
    }
}
