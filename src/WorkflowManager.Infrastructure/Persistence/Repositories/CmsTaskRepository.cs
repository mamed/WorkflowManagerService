using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the tasks of the CMS.
/// </summary>
/// <remarks>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the task and the record of its movement land together.
/// </remarks>
public sealed class CmsTaskRepository(WorkflowManagerDbContext context) : ICmsTaskRepository
{
    public async Task<CmsTask?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.CmsTasks
            .AsNoTracking()
            .FirstOrDefaultAsync(
                task => task.Id == id && task.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<CmsTaskPage> ListForCallerAsync(
        string userId,
        string tenantId,
        bool includeRestricted,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);

        // The queue of the officer is one reading: the tasks the officer holds and the
        // tasks nobody holds yet. The tasks of a team are not in it: they are in the
        // queue of the team.
        var query = context.CmsTasks
            .AsNoTracking()
            .Where(task => task.TenantId == tenantId)
            .Where(task => task.Status != CmsTaskStatuses.Completed && task.Status != CmsTaskStatuses.Cancelled)
            .Where(task =>
                task.AssigneeUserId == userId ||
                (task.AssigneeUserId == null && task.AssigneeGroupId == null));

        var filtered = Visible(filtered: query, includeRestricted);

        var total = await filtered.CountAsync(cancellationToken);

        var entities = await ordered(filtered)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new CmsTaskPage(
            entities.Select(entity => entity.ToDomain()).ToArray(),
            total);
    }

    public async Task<CmsTaskPage> ListForTeamsAsync(
        IReadOnlyCollection<string> groupIds,
        string tenantId,
        bool includeRestricted,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(groupIds);

        if (groupIds.Count == 0)
        {
            // A caller that belongs to no team has no team queue: an empty list and not
            // a query that reads everything.
            return new CmsTaskPage([], 0);
        }

        var query = context.CmsTasks
            .AsNoTracking()
            .Where(task => task.TenantId == tenantId)
            .Where(task => task.Status != CmsTaskStatuses.Completed && task.Status != CmsTaskStatuses.Cancelled)
            .Where(task => task.AssigneeGroupId != null && groupIds.Contains(task.AssigneeGroupId));

        var filtered = Visible(filtered: query, includeRestricted);

        var total = await filtered.CountAsync(cancellationToken);

        var entities = await ordered(filtered)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new CmsTaskPage(
            entities.Select(entity => entity.ToDomain()).ToArray(),
            total);
    }

    public async Task<IReadOnlyList<CmsTask>> ListForInstanceAsync(
        Guid instanceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.CmsTasks
            .AsNoTracking()
            .Where(task => task.WorkflowInstanceId == instanceId && task.TenantId == tenantId)
            .OrderByDescending(task => task.CreatedAtUtc)
            .ThenByDescending(task => task.Id)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlyList<CmsTask>> ListBreachedAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        if (batchSize < 1)
        {
            return [];
        }

        var entities = await context.CmsTasks
            .AsNoTracking()
            .Where(task => task.DueAtUtc != null && task.DueAtUtc <= now)
            .Where(task => task.Status != CmsTaskStatuses.Completed && task.Status != CmsTaskStatuses.Cancelled)
            .Where(task => task.AssigneeUserId != null)
            // A task that was escalated already is not escalated again: the escalation
            // climbs one level and not the whole chart of the organisation.
            .Where(task => task.EscalatedAtUtc == null)
            .OrderBy(task => task.DueAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task AddAsync(CmsTask task, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);

        var entity = new CmsTaskEntity();
        task.ApplyTo(entity);

        await context.CmsTasks.AddAsync(entity, cancellationToken);
    }

    public async Task SaveAsync(CmsTask task, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);

        var entity = context.CmsTasks.Local.FirstOrDefault(stored => stored.Id == task.Id)
            ?? await context.CmsTasks
                .FirstOrDefaultAsync(stored => stored.Id == task.Id, cancellationToken);

        if (entity is null)
        {
            // The row is gone — the task was removed while it was read. The store does
            // not create it: the claim of a task that is not there is a refusal, not a
            // write.
            throw new InvalidOperationException(
                $"The task '{task.Id}' is not in the store.");
        }

        var entry = context.Entry(entity);
        var token = entity.RowVersion;

        var values = new CmsTaskEntity();
        task.ApplyTo(values);
        entry.CurrentValues.SetValues(values);

        // The aggregate carries the token of the row it was loaded with. When the row
        // was changed by another request in the meantime, the write is compared against
        // the token of the aggregate: the database changes no row and refuses the write.
        // Two officers that claim the same task at the same moment are both refused, and
        // the second one does not take the task away from the first one.
        if (task.RowVersion != token)
        {
            entry.Property(stored => stored.RowVersion).OriginalValue = task.RowVersion;
        }

        // The token advances with every write, so the next request finds a row it cannot
        // write. The aggregate learns the new token: the write that follows in this
        // request is not a write that lost the race.
        entity.RowVersion = token + 1;
        task.AcceptRowVersion(token + 1);
    }

    /// <summary>
    /// Hides the tasks of a level the caller may not see by default.
    /// </summary>
    /// <remarks>
    /// The rule is the one of §4.5: a task of a level the caller may not see is neither
    /// listed nor counted. The count of the queue never changes with the level of a
    /// task.
    /// </remarks>
    private static IQueryable<CmsTaskEntity> Visible(
        IQueryable<CmsTaskEntity> filtered,
        bool includeRestricted)
    {
        var levels = new TaskLevelFilter(includeRestricted).AllowedLevelNames;

        return filtered.Where(task => levels.Contains(task.Classification));
    }

    /// <summary>
    /// The order of a queue: the task that is due first comes first, and the task
    /// without a deadline comes last.
    /// </summary>
    private static IOrderedQueryable<CmsTaskEntity> ordered(IQueryable<CmsTaskEntity> query) =>
        query
            .OrderBy(task => task.DueAtUtc == null)
            .ThenBy(task => task.DueAtUtc)
            .ThenBy(task => task.CreatedAtUtc)
            .ThenBy(task => task.Id);
}
