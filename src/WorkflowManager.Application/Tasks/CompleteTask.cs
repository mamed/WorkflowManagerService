using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The caller is done with a task.
/// </summary>
/// <remarks>
/// A task that waits for the approval of a stage may not be completed before the stage
/// is satisfied: the work of the task is not over while the approval of it is not
/// given.
/// </remarks>
public sealed record CompleteTaskRequest
    : CallerWriteRequestBase, IRequest<CompleteTaskResponse>, IAuthorizableRequest
{
    /// <summary>The task that is completed.</summary>
    public Guid TaskId { get; init; }

    public string Action => "task.completed";

    public string ResourceType => "Task";

    public string ResourceId => TaskId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowTaskClaim.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["assignee_user_id"] = UserId,
        };

}

/// <summary>The task, as it is after the completion.</summary>
public sealed record CompleteTaskResponse(TaskView Task);

/// <summary>
/// The caller is done with a task.
/// </summary>
public sealed class CompleteTaskHandler(
    ICmsTaskRepository repository,
    IAclEvaluator aclEvaluator,
    IApprovalStepRepository approvals,
    TaskSlaPolicy slaPolicy,
    IClock clock)
    : IRequestHandler<CompleteTaskRequest, CompleteTaskResponse>
{
    public async Task<CompleteTaskResponse> HandleAsync(
        CompleteTaskRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var task = await repository.FindAsync(request.TaskId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Task {request.TaskId} does not exist.");

        // The task of a level the caller may not see is refused without saying whether
        // it exists: the caller is not cleared for it, and he may not finishes it either.
        await TaskClearance.EnsureVisibleAsync(
            aclEvaluator,
            task.Classification,
            request.UserId,
            request.TenantId,
            "Task",
            request.TaskId.ToString(),
            cancellationToken);

        var now = clock.UtcNow;

        // The task waits for its approval: a task whose stage did not collect the
        // approvals it needs is not over, and completing it would close a work that
        // nobody approved.
        var stages = await approvals.ListForTaskAsync(task.Id, task.TenantId, cancellationToken);

        if (stages.Any(stage => ApprovalStages.IsRefused(ApprovalStages.RowsOfStage(stages, stage.StageNo))))
        {
            // The approval of the task was refused: the work of the task was not
            // approved, and the task is not completed. The refusal is told before the
            // stage that waits — a refused stage is closed, and the stage after it is
            // the one that would be named.
            throw new TaskApprovalRefusedException(
                "The approval of the task was refused.");
        }

        if (ApprovalStages.CurrentStageOf(stages) is not null)
        {
            throw new TaskAwaitingApprovalException(
                "The task waits for the approval of its stage.");
        }

        task.Complete(request.UserId, now);

        await repository.SaveAsync(task, cancellationToken);

        return new CompleteTaskResponse(TaskView.Of(task, now, slaPolicy));
    }
}
