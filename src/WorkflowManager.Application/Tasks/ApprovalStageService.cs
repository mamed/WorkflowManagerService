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

        // A stage that is decided by **one** officer has one row: a row per officer of a
        // stage that one decision closes would leave officers rows that are pending for
        // ever, and the queue of the approvals would show work that is already decided.
        //
        // A stage that is decided by one officer and that names several is **refused**:
        // the names that are dropped would be officers who are told that a stage waits
        // for them and that it never does.
        if (!stage.Mode.IsCollective() && stage.ApproverUserIds.Count > 1)
        {
            throw new ArgumentException(
                "A stage that is decided by one officer waits for one officer, and the " +
                "context names several.",
                nameof(stage));
        }

        var approvers = stage.Mode.IsCollective()
            ? stage.ApproverUserIds
            : stage.ApproverUserIds.Take(1).ToArray();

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
