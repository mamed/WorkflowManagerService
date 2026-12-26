using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The tasks of the officers of the CMS, in memory: what the platform wrote and what a
/// caller may read back.
/// </summary>
public sealed class FakeCmsTaskRepository : ICmsTaskRepository
{
    public Dictionary<Guid, CmsTask> Tasks { get; } = [];

    public Task<CmsTask?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken)
    {
        if (!Tasks.TryGetValue(id, out var task))
        {
            return Task.FromResult<CmsTask?>(null);
        }

        // The task of another tenant is not this one.
        return Task.FromResult<CmsTask?>(
            string.Equals(task.TenantId, tenantId, StringComparison.Ordinal)
                ? task
                : null);
    }

    public Task<CmsTaskPage> ListForCallerAsync(
        string userId,
        string tenantId,
        bool includeRestricted,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The queue of the officer is one reading: the tasks the officer holds and the
        // tasks nobody holds yet. The tasks of a team are not in it.
        var all = Visible(
            Tasks.Values.Where(task =>
                string.Equals(task.TenantId, tenantId, StringComparison.Ordinal) &&
                !task.IsClosed &&
                (task.IsHeldBy(userId) ||
                 (task.AssigneeUserId is null && task.AssigneeGroupId is null))),
            includeRestricted);

        return Task.FromResult(Page(all, page));
    }

    public Task<CmsTaskPage> ListForTeamsAsync(
        IReadOnlyCollection<string> groupIds,
        string tenantId,
        bool includeRestricted,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        if (groupIds.Count == 0)
        {
            return Task.FromResult(new CmsTaskPage([], 0));
        }

        var all = Visible(
            Tasks.Values.Where(task =>
                string.Equals(task.TenantId, tenantId, StringComparison.Ordinal) &&
                !task.IsClosed &&
                task.AssigneeGroupId is not null &&
                groupIds.Contains(task.AssigneeGroupId)),
            includeRestricted);

        return Task.FromResult(Page(all, page));
    }

    public Task<IReadOnlyList<CmsTask>> ListForInstanceAsync(
        Guid instanceId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<CmsTask> tasks = Tasks.Values
            .Where(task =>
                task.WorkflowInstanceId == instanceId &&
                string.Equals(task.TenantId, tenantId, StringComparison.Ordinal))
            .OrderByDescending(task => task.CreatedAtUtc)
            .ThenByDescending(task => task.Id)
            .ToArray();

        return Task.FromResult(tasks);
    }

    public Task<IReadOnlyList<CmsTask>> ListBreachedAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<CmsTask> late = Tasks.Values
            .Where(task =>
                task.DueAtUtc is not null &&
                task.DueAtUtc <= now &&
                !task.IsClosed &&
                task.AssigneeUserId is not null &&
                // A task that was escalated already is not escalated again: the
                // escalation climbs one level and not the whole chart.
                task.EscalatedAtUtc is null)
            .OrderBy(task => task.DueAtUtc)
            .Take(batchSize)
            .ToArray();

        return Task.FromResult(late);
    }

    public Task AddAsync(CmsTask task, CancellationToken cancellationToken)
    {
        Tasks[task.Id] = task;

        return Task.CompletedTask;
    }

    public Task SaveAsync(CmsTask task, CancellationToken cancellationToken)
    {
        if (!Tasks.ContainsKey(task.Id))
        {
            throw new InvalidOperationException($"The task '{task.Id}' is not in the store.");
        }

        Tasks[task.Id] = task;

        return Task.CompletedTask;
    }

    /// <summary>
    /// Hides the tasks of a level the caller may not see by default.
    /// </summary>
    private static IEnumerable<CmsTask> Visible(IEnumerable<CmsTask> tasks, bool includeRestricted)
    {
        var filter = new TaskLevelFilter(includeRestricted);

        return tasks.Where(task => filter.Allows(task.Classification));
    }

    /// <summary>The page of the queue, in the order of the queue.</summary>
    private static CmsTaskPage Page(IEnumerable<CmsTask> tasks, PageRequest page)
    {
        var ordered = tasks
            .OrderBy(task => task.DueAtUtc is null)
            .ThenBy(task => task.DueAtUtc)
            .ThenBy(task => task.CreatedAtUtc)
            .ThenBy(task => task.Id)
            .ToArray();

        return new CmsTaskPage(ordered.Skip(page.Offset).Take(page.PageSize).ToArray(), ordered.Length);
    }
}
