using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores approval tasks and finds the pending ones an actor may act on.
/// </summary>
public interface IApprovalRepository
{
    Task<ApprovalTask?> GetAsync(Guid approvalTaskId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ApprovalTask>> ListPendingForUserAsync(
        string userId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ApprovalTask>> ListPendingForGroupAsync(
        string groupId,
        CancellationToken cancellationToken);

    Task SaveAsync(ApprovalTask approvalTask, CancellationToken cancellationToken);
}
