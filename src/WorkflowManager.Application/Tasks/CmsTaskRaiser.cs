using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The raiser of the activity <c>CmsTask</c>: it raises the task of an officer.
/// </summary>
/// <remarks>
/// The parameters of the task are read from the context of the step, and the keys are
/// named by <see cref="TaskContext"/> and in no other place. A step whose context names
/// no officer raises no task, and the trail says that the work was skipped: a task of
/// nobody is a task in the queue of the officer, and the platform does not guess who the
/// work is for.
/// </remarks>
public sealed class CmsTaskRaiser(TaskAssignmentService tasks, IClock clock) : IWorkRaiser
{
    public string ActivityType => WorkflowActivityCatalogue.CmsTaskActivity;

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

        TaskAssignment assignment;

        try
        {
            var read = TaskContext.TaskOf(
                context,
                instance.TenantId,
                instance.Id,
                instance.InitiatedByUserId,
                clock.UtcNow);

            if (read is null)
            {
                // The context of the step names no officer: a task of nobody is a task
                // in the queue of the officer, and the platform does not guess who the
                // work is for.
                return new RaisedWork(
                [
                    new AuditRecord(
                        "task.not_raised",
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["step_key"] = stepKey,
                            ["reason"] = "the context of the step names no officer",
                        }),
                ],
                new Dictionary<string, string?>(StringComparer.Ordinal));
            }

            assignment = read;
        }
        catch (TaskContextRefusedException refused)
        {
            // The context of the step names something the platform does not accept: the
            // task is not raised, and the trail says why.
            return new RaisedWork(
            [
                new AuditRecord(
                    "task.not_raised",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["step_key"] = stepKey,
                        ["reason"] = refused.Message,
                    }),
            ],
            new Dictionary<string, string?>(StringComparer.Ordinal));
        }

        if (assignment is null)
        {
            // The work was skipped, and the trail says so: a step that raises no work
            // is not a step that raised no work.
            return new RaisedWork(
            [
                new AuditRecord(
                    "task.not_raised",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["step_key"] = stepKey,
                        ["reason"] = "the context of the step names no officer",
                    }),
            ],
            new Dictionary<string, string?>(StringComparer.Ordinal));
        }

        var task = await tasks.AssignAsync(assignment, cancellationToken);

        return new RaisedWork(
        [
            new AuditRecord(
                "task.assigned",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["task_id"] = task.Id.ToString(),
                    ["assignee_user_id"] = task.AssigneeUserId ?? string.Empty,
                    ["assignee_group_id"] = task.AssigneeGroupId ?? string.Empty,
                }),
        ],
        new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            // The identity of the task is published for the steps that come after this
            // one: the step that raises the approval of the task needs to know it.
            [TaskContext.RaisedTaskIdKey] = task.Id.ToString(),
        });
    }
}
