using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The task, between the row of the platform and the row of the domain.
/// </summary>
internal static class TaskMappings
{
    /// <summary>
    /// The row of the task.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The row carries a state or a level the domain does not know: the row is broken,
    /// and the operator reads which one it carries in the log of the failure.
    /// </exception>
    public static CmsTask ToDomain(this CmsTaskEntity entity)
    {
        if (!CmsTaskStatuses.TryParse(entity.Status, out var status))
        {
            throw new InvalidOperationException(
                $"The state of the task '{entity.Status}' is not known.");
        }

        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of the task '{entity.Classification}' is not known.");
        }

        return CmsTask.Restore(
            entity.Id,
            entity.TenantId,
            entity.Title,
            entity.CorrespondenceId,
            entity.WorkflowInstanceId,
            entity.AssigneeUserId,
            entity.AssigneeGroupId,
            status,
            entity.DueAtUtc,
            classification,
            entity.CreatedBy,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.EscalatedAtUtc,
            entity.RowVersion);
    }

    /// <summary>
    /// Writes the row of the task.
    /// </summary>
    public static void ApplyTo(this CmsTask task, CmsTaskEntity entity)
    {
        entity.Id = task.Id;
        entity.TenantId = task.TenantId;
        entity.Title = task.Title;
        entity.CorrespondenceId = task.CorrespondenceId;
        entity.WorkflowInstanceId = task.WorkflowInstanceId;
        entity.AssigneeUserId = task.AssigneeUserId;
        entity.AssigneeGroupId = task.AssigneeGroupId;
        entity.Status = task.Status.ToWire();
        entity.DueAtUtc = task.DueAtUtc;
        entity.Classification = task.Classification.ToWire();
        entity.CreatedBy = task.CreatedBy;
        entity.CreatedAtUtc = task.CreatedAtUtc;
        entity.UpdatedAtUtc = task.UpdatedAtUtc;
        entity.EscalatedAtUtc = task.EscalatedAtUtc;
    }
}

/// <summary>
/// The stage of an approval, between the row of the platform and the row of the domain.
/// </summary>
internal static class ApprovalStepMappings
{
    /// <summary>
    /// The row of the stage.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The row carries a mode, a decision or a level the domain does not know: the row is
    /// broken, and the operator reads which one it carries in the log of the failure.
    /// </exception>
    public static ApprovalStep ToDomain(this ApprovalStepEntity entity)
    {
        if (!ApprovalModes.TryParse(entity.Mode, out var mode))
        {
            throw new InvalidOperationException(
                $"The mode of the approval '{entity.Mode}' is not known.");
        }

        if (!ApprovalDecisions.TryParse(entity.Decision, out var decision))
        {
            throw new InvalidOperationException(
                $"The decision of the approval '{entity.Decision}' is not known.");
        }

        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of the approval '{entity.Classification}' is not known.");
        }

        return ApprovalStep.Restore(
            entity.Id,
            entity.TenantId,
            entity.TaskId,
            entity.CorrespondenceId,
            entity.StageNo,
            mode,
            entity.RequiredCount,
            entity.ApproverUserId,
            decision,
            entity.DecidedBy,
            entity.Comment,
            classification,
            entity.DecidedAtUtc,
            entity.CreatedBy,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.RowVersion);
    }

    /// <summary>
    /// Writes the row of the stage.
    /// </summary>
    public static void ApplyTo(this ApprovalStep step, ApprovalStepEntity entity)
    {
        entity.Id = step.Id;
        entity.TenantId = step.TenantId;
        entity.TaskId = step.TaskId;
        entity.CorrespondenceId = step.CorrespondenceId;
        entity.StageNo = step.StageNo;
        entity.Mode = step.Mode.ToWire();
        entity.RequiredCount = step.RequiredCount;
        entity.ApproverUserId = step.ApproverUserId;
        entity.Decision = step.Decision.ToWire();
        entity.DecidedBy = step.DecidedBy;
        entity.Comment = step.Comment;
        entity.Classification = step.Classification.ToWire();
        entity.DecidedAtUtc = step.DecidedAtUtc;
        entity.CreatedBy = step.CreatedBy;
        entity.CreatedAtUtc = step.CreatedAtUtc;
        entity.UpdatedAtUtc = step.UpdatedAtUtc;
    }
}
