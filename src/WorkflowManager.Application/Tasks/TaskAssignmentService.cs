using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// Raises the tasks of the officers.
/// </summary>
/// <remarks>
/// The service is the one place that writes the table of the tasks: a task is raised in
/// one row, and the write happens in the transaction of the request that raised it.
/// <para>
/// The stages of the approvals are raised by the service of the stages: the two pieces
/// have different callers and different failure modes, and a service that does both
/// grows into a service that knows both.
/// </para>
/// </remarks>
public sealed class TaskAssignmentService(ICmsTaskRepository tasks)
{
    /// <summary>
    /// Raises a task for an officer.
    /// </summary>
    /// <remarks>
    /// The task belongs to a **team** (the queue it is in) and it is held by **at most
    /// one officer**: a task of a team that a member takes keeps its team — it is still
    /// the work of the team — and gains a holder.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The task has no title.
    /// </exception>
    public async Task<CmsTask> AssignAsync(
        TaskAssignment assignment,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assignment);

        if (string.IsNullOrWhiteSpace(assignment.Title))
        {
            throw new ArgumentException("A task needs a title.", nameof(assignment));
        }

        if (string.IsNullOrWhiteSpace(assignment.AssigneeUserId)
            && string.IsNullOrWhiteSpace(assignment.AssigneeGroupId))
        {
            // A task of nobody is a task in the queue of the officer, and the work of the
            // officer is raised for an officer or for a team.
            throw new ArgumentException(
                "A task is raised for an officer or for a team.",
                nameof(assignment));
        }

        var task = CmsTask.Create(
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
}
