using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The task the platform raises for an officer.
/// </summary>
/// <remarks>
/// The task is raised by the platform and not by a caller: the work of an item belongs
/// to the officer the item was routed to, and the platform raises the task that carries
/// that work.
/// </remarks>
/// <param name="TenantId">The tenant the task belongs to.</param>
/// <param name="Title">What the task is about.</param>
/// <param name="CorrespondenceId">The item the task is about, when it is about one.</param>
/// <param name="WorkflowInstanceId">The instance of the workflow the task belongs to.</param>
/// <param name="AssigneeUserId">The officer the task is given to.</param>
/// <param name="AssigneeGroupId">The team the task is given to.</param>
/// <param name="DueAtUtc">The deadline of the task.</param>
/// <param name="Classification">The level of sensitivity of the task.</param>
/// <param name="CreatedBy">The officer the task is raised for.</param>
/// <param name="Now">The moment the task is raised at.</param>
public sealed record TaskAssignment(
    string TenantId,
    string Title,
    Guid? CorrespondenceId,
    Guid? WorkflowInstanceId,
    string? AssigneeUserId,
    string? AssigneeGroupId,
    DateTimeOffset? DueAtUtc,
    CorrespondenceClassification Classification,
    string CreatedBy,
    DateTimeOffset Now);

/// <summary>
/// One stage of the approval of a task.
/// </summary>
/// <param name="StageNo">The number of the stage.</param>
/// <param name="Mode">How the stage is decided.</param>
/// <param name="RequiredCount">The number of approvals the stage needs.</param>
/// <param name="ApproverUserIds">
/// The officers the stage waits for. A stage that is decided by several officers has
/// one row per officer.
/// </param>
public sealed record ApprovalStageAssignment(
    int StageNo,
    ApprovalMode Mode,
    int RequiredCount,
    IReadOnlyList<string> ApproverUserIds);
