using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The caller gives a task back to the queue.
/// </summary>
/// <remarks>
/// Only the officer who holds the task may give it back: a task that nobody holds is
/// already in the queue, and a task that another officer holds is not the caller's to
/// release.
/// </remarks>
public sealed record ReleaseTaskRequest
    : CallerWriteRequestBase, IRequest<ReleaseTaskResponse>, IAuthorizableRequest
{
    /// <summary>The task that is given back.</summary>
    public Guid TaskId { get; init; }

    public string Action => "task.released";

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

/// <summary>The task, as it is after the release.</summary>
public sealed record ReleaseTaskResponse(TaskView Task);

/// <summary>
/// The caller gives a task back to the queue.
/// </summary>
public sealed class ReleaseTaskHandler(
    ICmsTaskRepository repository,
    IAclEvaluator aclEvaluator,
    TaskSlaPolicy slaPolicy,
    IClock clock)
    : IRequestHandler<ReleaseTaskRequest, ReleaseTaskResponse>
{
    public async Task<ReleaseTaskResponse> HandleAsync(
        ReleaseTaskRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var task = await repository.FindAsync(request.TaskId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Task {request.TaskId} does not exist.");

        // The task of a level the caller may not see is refused without saying whether
        // it exists: the caller is not cleared for it, and he may not gives back it either.
        await TaskClearance.EnsureVisibleAsync(
            aclEvaluator,
            task.Classification,
            request.UserId,
            request.TenantId,
            "Task",
            request.TaskId.ToString(),
            cancellationToken);

        var now = clock.UtcNow;

        task.Release(request.UserId, now);

        await repository.SaveAsync(task, cancellationToken);

        return new ReleaseTaskResponse(TaskView.Of(task, now, slaPolicy));
    }
}
