using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// Reads one task of the queue of the caller.
/// </summary>
public sealed record ReadTaskRequest
    : IRequest<ReadTaskResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller that reads the task.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The task that is read.</summary>
    public Guid TaskId { get; init; }

    public string Action => "task.read";

    public string ResourceType => "Task";

    public string ResourceId => TaskId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowTaskRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        if (TaskId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(TaskId), "A task is required.");
        }
    }
}

/// <summary>The task that was read.</summary>
public sealed record ReadTaskResponse(TaskView Task);

/// <summary>
/// Reads one task of the queue of the caller.
/// </summary>
public sealed class ReadTaskHandler(
    ICmsTaskRepository repository,
    IAclEvaluator aclEvaluator,
    TaskSlaPolicy slaPolicy,
    IClock clock)
    : IRequestHandler<ReadTaskRequest, ReadTaskResponse>
{
    public async Task<ReadTaskResponse> HandleAsync(
        ReadTaskRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var task = await repository.FindAsync(request.TaskId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Task {request.TaskId} does not exist.");

        // The task of a level the caller may not see is refused without saying whether it
        // exists: the answer of a queue never tells the caller about the tasks he may
        // not see.
        if (!new TaskLevelFilter(IncludeRestricted: false).Allows(task.Classification))
        {
            await TaskClearance.EnsureClearedAsync(
                aclEvaluator,
                request.UserId,
                request.TenantId,
                "Task",
                request.TaskId.ToString(),
                cancellationToken);
        }

        return new ReadTaskResponse(TaskView.Of(task, clock.UtcNow, slaPolicy));
    }
}
