using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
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

    public async Task<RaisedWork> RaiseAsync(
        WorkflowInstance instance,
        string stepKey,
        string previousStepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(context);

        if (string.Equals(previousStepKey, stepKey, StringComparison.Ordinal))
        {
            // The instance did not move: the work of the step was raised when it moved
            // the first time, and a step that runs again does not raise the work again.
            return RaisedWork.Nothing;
        }

        var stage = TaskContext.StageOf(context);

        if (stage is null)
        {
            return new RaisedWork(
            [
                new AuditRecord(
                    "approval.not_raised",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["step_key"] = stepKey,
                        ["reason"] = "the context of the step names no stage",
                    }),
            ],
            new Dictionary<string, string?>(StringComparer.Ordinal));
        }

        // The task of the stage is the one the steps of the workflow published when the
        // task was raised: the identity of a task is minted by the platform. The context
        // of the step may name one as well — the caller of the advance writes it — and
        // the task it names has to be a task **of this workflow**: a caller may not
        // point the approval of a workflow at the task of another one.
        var taskId = TaskContext.ApprovalTaskIdOf(instance.PublishedContext)
            ?? TaskContext.ApprovalTaskIdOf(context);

        var task = taskId is null
            ? null
            : await tasks.FindAsync(taskId.Value, instance.TenantId, cancellationToken);

        if (task is not null && task.WorkflowInstanceId != instance.Id)
        {
            // The task is of another workflow: the stage is not raised for it.
            task = null;
        }

        if (task is null)
        {
            return new RaisedWork(
            [
                new AuditRecord(
                    "approval.not_raised",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["step_key"] = stepKey,
                        ["reason"] = "the task of the stage is not there",
                    }),
            ],
            new Dictionary<string, string?>(StringComparer.Ordinal));
        }

        if (stage.Mode == ApprovalMode.Conditional
            && task.Classification == CorrespondenceClassification.Normal)
        {
            // A conditional stage applies only to a task that is not of the default
            // level: a task of the default level skips it.
            return new RaisedWork(
            [
                new AuditRecord(
                    "approval.not_raised",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["step_key"] = stepKey,
                        ["reason"] = "the task is of the default level",
                    }),
            ],
            new Dictionary<string, string?>(StringComparer.Ordinal));
        }

        IReadOnlyList<ApprovalStep> raised;

        try
        {
            raised = await stages.RaiseAsync(
                task,
                stage,
                instance.InitiatedByUserId,
                clock.UtcNow,
                cancellationToken);
        }
        catch (ApprovalStageRefusedException refused)
        {
            // The stage is refused by its own rule: the trail says why, and the work of
            // the step is not raised.
            return new RaisedWork(
            [
                new AuditRecord(
                    "approval.not_raised",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["step_key"] = stepKey,
                        ["reason"] = refused.Message,
                    }),
            ],
            new Dictionary<string, string?>(StringComparer.Ordinal));
        }

        return new RaisedWork(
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
        ],
        new Dictionary<string, string?>(StringComparer.Ordinal));
    }
}
