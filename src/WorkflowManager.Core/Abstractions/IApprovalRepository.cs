using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores approval tasks and finds the pending ones an actor may act on.
/// </summary>
public interface IApprovalRepository
{
    Task<ApprovalTask?> GetAsync(Guid approvalTaskId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the gates the user may act on: the ones assigned to the user and the
    /// ones assigned to one of the groups the user belongs to.
    /// </summary>
    /// <remarks>
    /// The groups are part of the question and not a loop of the caller: a user who
    /// belongs to many groups would otherwise cost one query per group.
    /// </remarks>
    Task<IReadOnlyList<ApprovalTask>> ListPendingForUserAndGroupsAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> groupIds,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many gates the user may act on, so a caller knows how many pages there are.
    /// </summary>
    Task<int> CountPendingForUserAndGroupsAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> groupIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// The gates that waited for their deadline and have not been decided.
    /// </summary>
    Task<IReadOnlyList<ApprovalTask>> ListExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken);

    Task SaveAsync(ApprovalTask approvalTask, CancellationToken cancellationToken);
}
