using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the tasks of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction, so the task and the record of its movement land together.
/// </remarks>
public interface ICmsTaskRepository
{
    /// <summary>
    /// The task of an identity, or nothing when there is none.
    /// </summary>
    Task<CmsTask?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// A page of the queue of the caller: the tasks nobody holds and the ones the caller
    /// holds.
    /// </summary>
    /// <param name="userId">The officer whose queue is read.</param>
    /// <param name="tenantId">The tenant the officer belongs to.</param>
    /// <param name="includeRestricted">
    /// Whether the tasks of a level the caller may not see by default are part of the
    /// page.
    /// </param>
    /// <param name="page">The page that is asked for.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<CmsTaskPage> ListForCallerAsync(
        string userId,
        string tenantId,
        bool includeRestricted,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// A page of the queue of the teams of the caller.
    /// </summary>
    /// <param name="groupIds">The teams the caller belongs to.</param>
    /// <param name="tenantId">The tenant the caller belongs to.</param>
    /// <param name="includeRestricted">
    /// Whether the tasks of a level the caller may not see by default are part of the
    /// page.
    /// </param>
    /// <param name="page">The page that is asked for.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<CmsTaskPage> ListForTeamsAsync(
        IReadOnlyCollection<string> groupIds,
        string tenantId,
        bool includeRestricted,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// The tasks of an instance of a workflow, the newest first.
    /// </summary>
    /// <remarks>
    /// A step that raises the approval of a task finds the task it is about through the
    /// context, and — when the context names none — through the tasks of the instance:
    /// the identity of a task is minted by the platform, and the caller cannot name it.
    /// </remarks>
    Task<IReadOnlyList<CmsTask>> ListForInstanceAsync(
        Guid instanceId,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// The tasks of a tenant whose deadline has passed, in a batch.
    /// </summary>
    /// <remarks>
    /// The job of the escalation reads them: a task that is late is escalated to the
    /// manager of the officer who holds it. The round serves every tenant of the
    /// platform, so the list is not filtered by a tenant.
    /// </remarks>
    Task<IReadOnlyList<CmsTask>> ListBreachedAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a task. The unit of work commits it.
    /// </summary>
    Task AddAsync(CmsTask task, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a task that was changed. The unit of work commits it.
    /// </summary>
    Task SaveAsync(CmsTask task, CancellationToken cancellationToken);
}

/// <summary>
/// One page of tasks and the number of the tasks behind it.
/// </summary>
/// <param name="Items">The tasks of the page.</param>
/// <param name="Total">The number of the tasks that match the question.</param>
public sealed record CmsTaskPage(IReadOnlyList<CmsTask> Items, int Total);
