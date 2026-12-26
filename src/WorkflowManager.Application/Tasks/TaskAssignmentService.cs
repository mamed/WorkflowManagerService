using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// Raises the tasks of the officers and the stages of their approvals.
/// </summary>
/// <remarks>
/// The service is the one place that writes the two tables of the D16 model: a task is
/// raised in one row and a stage in one row per officer, and the two are written in the
/// transaction of the request that raised them.
/// </remarks>
public sealed class TaskAssignmentService(
    ICmsTaskRepository tasks,
    IApprovalStepRepository approvals,
    IClock clock)
{
    /// <summary>
    /// Raises a task for an officer.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The task carries neither an officer nor a team, or both.
    /// </exception>
    public async Task<CmsTask> AssignAsync(
        TaskAssignment assignment,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assignment);

        var task = CmsTask.Create(
            Guid.NewGuid(),
            assignment.TenantId,
            assignment.Title,
            assignment.CorrespondenceId,
            assignment.WorkflowInstanceId,
            assignment.AssigneeUserId,
            assignment.AssigneeGroupId,
            assignment.DueAtUtc,
            assignment.Classification,
            assignment.CreatedBy,
            assignment.Now);

        await tasks.AddAsync(task, cancellationToken);

        return task;
    }

    /// <summary>
    /// Raises one stage of the approval of a task.
    /// </summary>
    /// <remarks>
    /// A stage that is decided by several officers has one row per officer, and the rows
    /// of one stage share their number of stage: the stage is satisfied when the count
    /// of approvals it needs is collected.
    /// </remarks>
    public async Task<IReadOnlyList<ApprovalStep>> RaiseAsync(
        Guid taskId,
        string tenantId,
        Guid? correspondenceId,
        CorrespondenceClassification classification,
        ApprovalStageAssignment stage,
        string createdBy,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stage);

        if (stage.ApproverUserIds.Count == 0)
        {
            throw new ArgumentException(
                "A stage of an approval waits for at least one officer.",
                nameof(stage));
        }

        var now = clock.UtcNow;
        var raised = new List<ApprovalStep>(stage.ApproverUserIds.Count);

        foreach (var approver in stage.ApproverUserIds)
        {
            var step = ApprovalStep.Create(
                Guid.NewGuid(),
                tenantId,
                taskId,
                correspondenceId,
                stage.StageNo,
                stage.Mode,
                stage.RequiredCount,
                approver,
                classification,
                createdBy,
                now);

            await approvals.AddAsync(step, cancellationToken);

            raised.Add(step);
        }

        return raised;
    }
}
