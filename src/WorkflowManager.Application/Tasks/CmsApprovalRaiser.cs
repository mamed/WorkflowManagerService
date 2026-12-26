using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The raiser of the activity <c>CmsApproval</c>: it raises the stage of an approval.
/// </summary>
/// <remarks>
/// The stage belongs to a task, and the task is read from the context of the step. A
/// step whose context names no task, or names a task that is not there, raises no stage,
/// and the trail says that the work was skipped.
/// </remarks>
public sealed class CmsApprovalRaiser(
    ICmsTaskRepository tasks,
    ApprovalStageService stages,
    IClock clock) : IWorkRaiser
{
    public string ActivityType => WorkflowActivityCatalogue.CmsApprovalActivity;

    public async Task<IReadOnlyList<AuditRecord>> RaiseAsync(
        WorkflowInstance instance,
        string stepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(context);

        var stage = TaskContext.StageOf(context);
        var taskId = TaskContext.ApprovalTaskIdOf(context);

        if (stage is null || taskId is null)
        {
            return
            [
                new AuditRecord(
                    "approval.not_raised",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["step_key"] = stepKey,
                        ["reason"] = "the context of the step names no task",
                    }),
            ];
        }

        var task = await tasks.FindAsync(taskId.Value, instance.TenantId, cancellationToken);

        if (task is null)
        {
            return
            [
                new AuditRecord(
                    "approval.not_raised",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["step_key"] = stepKey,
                        ["reason"] = "the task of the stage is not there",
                    }),
            ];
        }

        var raised = await stages.RaiseAsync(
            task,
            stage,
            instance.InitiatedByUserId,
            clock.UtcNow,
            cancellationToken);

        return
        [
            new AuditRecord(
                "approval.requested",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["task_id"] = task.Id.ToString(),
                    ["stage_no"] = stage.StageNo.ToString(CultureInfo.InvariantCulture),
                    ["mode"] = stage.Mode.ToWire(),
                    ["stages"] = raised.Count.ToString(CultureInfo.InvariantCulture),
                }),
        ];
    }
}
