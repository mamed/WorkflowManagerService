using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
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

    public async Task<IReadOnlyList<AuditRecord>> RaiseAsync(
        WorkflowInstance instance,
        string stepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(context);

        var assignment = TaskContext.TaskOf(
            context,
            instance.TenantId,
            instance.Id,
            instance.InitiatedByUserId,
            clock.UtcNow);

        if (assignment is null)
        {
            // The work was skipped, and the trail says so: a step that raises no work
            // is not a step that raised no work.
            return
            [
                new AuditRecord(
                    "task.not_raised",
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["step_key"] = stepKey,
                        ["reason"] = "the context of the step names no officer",
                    }),
            ];
        }

        var task = await tasks.AssignAsync(assignment, cancellationToken);

        return
        [
            new AuditRecord(
                "task.assigned",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["task_id"] = task.Id.ToString(),
                    ["assignee_user_id"] = task.AssigneeUserId ?? string.Empty,
                    ["assignee_group_id"] = task.AssigneeGroupId ?? string.Empty,
                }),
        ];
    }
}
