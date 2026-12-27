using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// Raises the stages of the approvals of the tasks.
/// </summary>
/// <remarks>
/// The service is the one place that writes the table of the stages: a stage that is
/// decided by several officers has one row per officer, and the rows of one stage share
/// their number of stage.
/// </remarks>
public sealed class ApprovalStageService(IApprovalStepRepository approvals)
{
    /// <summary>
    /// Raises one stage of the approval of a task.
    /// </summary>
    /// <remarks>
    /// The stage waits for at least one officer: the caller of the service reads the
    /// officers out of the context of the step, and the domain refuses a stage that
    /// waits for nobody.
    /// </remarks>
    public async Task<IReadOnlyList<ApprovalStep>> RaiseAsync(
        CmsTask task,
        ApprovalStageAssignment stage,
        string createdBy,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(stage);

        // The rule of the stage is the rule of the domain: a stage that is decided by
        // one officer waits for one officer.
        ApprovalStages.EnsureTheApproversFitTheMode(stage.Mode, stage.ApproverUserIds.Count);

        // A stage that is decided by **one** officer has one row: a row per officer of a
        // stage that one decision closes would leave officers rows that are pending for
        // ever, and the queue of the approvals would show work that is already decided.
        var approvers = stage.Mode.IsCollective()
            ? stage.ApproverUserIds
            : stage.ApproverUserIds.Take(1).ToArray();

        // The stage number of a task is unique: a stage that is raised twice for the
        // same number is a stage raised for the wrong work.
        var existing = await approvals.ListForTaskAsync(task.Id, task.TenantId, cancellationToken);

        if (existing.Any(step => step.StageNo == stage.StageNo && step.Decision != ApprovalDecision.Returned))
        {
            // The stage of that number is there: a stage is raised once for a task, and
            // only a stage that went back — a stage that was **returned** — is raised
            // again.
            throw new ApprovalStageRefusedException(
                $"The task already carries a stage of the number {stage.StageNo}.");
        }

        var raised = new List<ApprovalStep>(approvers.Count);

        foreach (var approver in approvers)
        {
            var step = ApprovalStep.Create(
                task.TenantId,
                task.Id,
                task.CorrespondenceId,
                stage.StageNo,
                stage.Mode,
                stage.RequiredCount,
                approver,
                task.Classification,
                createdBy,
                now);

            await approvals.AddAsync(step, cancellationToken);

            raised.Add(step);
        }

        return raised;
    }
}
