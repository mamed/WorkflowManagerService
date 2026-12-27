using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The task, as the layer above reads it.
/// </summary>
/// <remarks>
/// The view carries the state of the service level **as it is at the moment of the
/// read**: the state is computed and never stored, so a view that carried a stored
/// value would carry a value that went out of date while nobody wrote anything.
/// </remarks>
/// <param name="Id">The identity of the task.</param>
/// <param name="CorrespondenceId">The item the task is about, when it is about one.</param>
/// <param name="Title">What the task is about.</param>
/// <param name="Status">The state of the task.</param>
/// <param name="SlaState">The state of the service level of the task.</param>
/// <param name="AssigneeUserId">The officer who holds the task, when it is held by one.</param>
/// <param name="AssigneeGroupId">The team the task belongs to, when it belongs to one.</param>
/// <param name="Classification">The level of sensitivity of the task.</param>
/// <param name="DueAtUtc">The deadline of the task, when it has one.</param>
public sealed record TaskView(
    Guid Id,
    Guid? CorrespondenceId,
    string Title,
    CmsTaskStatus Status,
    TaskSlaState SlaState,
    string? AssigneeUserId,
    string? AssigneeGroupId,
    CorrespondenceClassification Classification,
    DateTimeOffset? DueAtUtc)
{
    /// <summary>
    /// The task, as the layer above reads it.
    /// </summary>
    public static TaskView Of(CmsTask task, DateTimeOffset now, TaskSlaPolicy policy) =>
        new(
            task.Id,
            task.CorrespondenceId,
            task.Title,
            task.Status,
            task.SlaStateAt(now, policy),
            task.AssigneeUserId,
            task.AssigneeGroupId,
            task.Classification,
            task.DueAtUtc);
}

/// <summary>
/// The stage of an approval, as the layer above reads it.
/// </summary>
/// <param name="Id">The identity of the stage.</param>
/// <param name="TaskId">The task the stage belongs to.</param>
/// <param name="StageNo">The number of the stage.</param>
/// <param name="Mode">How the stage is decided.</param>
/// <param name="RequiredCount">The number of approvals the stage needs.</param>
/// <param name="Decision">The decision that was taken on the stage, if one was.</param>
/// <param name="DecidedBy">The officer that took the decision.</param>
/// <param name="Classification">The level of sensitivity of the stage.</param>
/// <param name="DecidedAtUtc">The moment the decision was taken.</param>
public sealed record ApprovalStepView(
    Guid Id,
    Guid TaskId,
    int StageNo,
    ApprovalMode Mode,
    int RequiredCount,
    ApprovalDecision Decision,
    string? DecidedBy,
    CorrespondenceClassification Classification,
    DateTimeOffset? DecidedAtUtc)
{
    /// <summary>
    /// The stage, as the layer above reads it.
    /// </summary>
    public static ApprovalStepView Of(ApprovalStep step) =>
        new(
            step.Id,
            step.TaskId,
            step.StageNo,
            step.Mode,
            step.RequiredCount,
            step.Decision,
            step.DecidedBy,
            step.Classification,
            step.DecidedAtUtc);
}
