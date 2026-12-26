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
    : IRequest<ReleaseTaskResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller that gives the task back.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The task that is given back.</summary>
    public Guid TaskId { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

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

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > 128)
        {
            yield return new ValidationFailure(
                nameof(IdempotencyKey),
                "A key of idempotency is at most 128 characters long.");
        }
    }
}

/// <summary>The task, as it is after the release.</summary>
public sealed record ReleaseTaskResponse(TaskView Task);

/// <summary>
/// The caller gives a task back to the queue.
/// </summary>
public sealed class ReleaseTaskHandler(
    ICmsTaskRepository repository,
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

        var now = clock.UtcNow;

        task.Release(request.UserId, now);

        await repository.SaveAsync(task, cancellationToken);

        return new ReleaseTaskResponse(TaskView.Of(task, now, slaPolicy));
    }
}
