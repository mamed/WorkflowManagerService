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
    : IRequest<CompleteTaskResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller that completes the task.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The task that is completed.</summary>
    public Guid TaskId { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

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

/// <summary>The task, as it is after the completion.</summary>
public sealed record CompleteTaskResponse(TaskView Task);

/// <summary>
/// The caller is done with a task.
/// </summary>
public sealed class CompleteTaskHandler(
    ICmsTaskRepository repository,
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

        var now = clock.UtcNow;

        // The task waits for its approval: a task whose stage did not collect the
        // approvals it needs is not over, and completing it would close a work that
        // nobody approved.
        var stages = await approvals.ListForTaskAsync(task.Id, task.TenantId, cancellationToken);

        var open = ApprovalStages.CurrentStageOf(stages);

        if (open is not null)
        {
            var rows = ApprovalStages.RowsOfStage(stages, open.StageNo);

            throw new TaskAwaitingApprovalException(
                "The task waits for the approval of its stage.");
        }

        task.Complete(request.UserId, now);

        await repository.SaveAsync(task, cancellationToken);

        return new CompleteTaskResponse(TaskView.Of(task, now, slaPolicy));
    }
}
