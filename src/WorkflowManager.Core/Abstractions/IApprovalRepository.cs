using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores approval tasks and finds the pending ones an actor may act on.
/// </summary>
public interface IApprovalRepository
{
    Task<ApprovalTask?> GetAsync(Guid approvalTaskId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ApprovalTask>> ListPendingForUserAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ApprovalTask>> ListPendingForGroupAsync(
        string tenantId,
        string groupId,
        CancellationToken cancellationToken);

    /// <summary>
    /// The gates that waited for their deadline and have not been decided.
    /// </summary>
    Task<IReadOnlyList<ApprovalTask>> ListExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken);

    Task SaveAsync(ApprovalTask approvalTask, CancellationToken cancellationTask);
}
