using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the stages of the approvals of the tasks of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction, so the stage and the record of its movement land
/// together.
/// </remarks>
public interface IApprovalStepRepository
{
    /// <summary>
    /// The stage of an identity, or nothing when there is none.
    /// </summary>
    Task<ApprovalStep?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// Every stage of a task, in the order of the stages.
    /// </summary>
    Task<IReadOnlyList<ApprovalStep>> ListForTaskAsync(
        Guid taskId,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// The stages that wait for the officer, in the order of the stages.
    /// </summary>
    /// <remarks>
    /// The list is the queue of the approvals of the officer: the stages that were not
    /// decided yet and that name the officer.
    /// </remarks>
    Task<IReadOnlyList<ApprovalStep>> ListPendingForApproverAsync(
        string approverUserId,
        string tenantId,
        bool includeRestricted,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many stages wait for the officer.
    /// </summary>
    Task<int> CountPendingForApproverAsync(
        string approverUserId,
        string tenantId,
        bool includeRestricted,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a stage. The unit of work commits it.
    /// </summary>
    Task AddAsync(ApprovalStep step, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a stage that was changed. The unit of work commits it.
    /// </summary>
    Task SaveAsync(ApprovalStep step, CancellationToken cancellationToken);
}
