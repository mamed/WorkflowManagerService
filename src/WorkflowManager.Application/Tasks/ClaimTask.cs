using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The caller takes a task of the queue.
/// </summary>
/// <remarks>
/// A task is held by one officer at a time. The claim of a task that another officer
/// holds is refused with a code of its own, so the caller learns that the task is taken
/// and not merely that the request failed.
/// </remarks>
public sealed record ClaimTaskRequest
    : IRequest<ClaimTaskResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller that takes the task.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The task that is taken.</summary>
    public Guid TaskId { get; init; }

    /// <summary>
    /// Whether the task is taken out of the queue of a team.
    /// </summary>
    /// <remarks>
    /// The queue of the officer and the queue of the team are two queues, and a task
    /// belongs to one of them: a task of a team is taken out of the queue of the team,
    /// and a task that belongs to nobody is taken out of the queue of the officer.
    /// </remarks>
    public bool FromTeamQueue { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "task.claimed";

    public string ResourceType => "Task";

    public string ResourceId => TaskId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowTaskClaim.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says who took which task. It carries no free text: the trail of the
    /// platform holds no text of the caller (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["assignee_user_id"] = UserId,
            ["from_team_queue"] = FromTeamQueue ? "true" : "false",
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

/// <summary>The task, as it is after the claim.</summary>
public sealed record ClaimTaskResponse(TaskView Task);

/// <summary>
/// The caller takes a task of the queue.
/// </summary>
public sealed class ClaimTaskHandler(
    ICmsTaskRepository repository,
    IUserGroupRepository groups,
    TaskSlaPolicy slaPolicy,
    IClock clock)
    : IRequestHandler<ClaimTaskRequest, ClaimTaskResponse>
{
    public async Task<ClaimTaskResponse> HandleAsync(
        ClaimTaskRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var task = await repository.FindAsync(request.TaskId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Task {request.TaskId} does not exist.");

        // The two queues are two queues: a task of a team is taken out of the queue of
        // the team, and a task that belongs to nobody is taken out of the queue of the
        // officer. A task taken out of the wrong queue is a request that names the wrong
        // thing, and the answer says so.
        //
        // A task that the officer **holds** is in his queue whichever queue it was taken
        // from: the second claim of the holder is the officer picking the work up, and
        // it is allowed on both routes.
        if (!task.IsHeldBy(request.UserId))
        {
            if (request.FromTeamQueue && !task.IsTeamTask)
            {
                throw new TaskNotInQueueException("The task does not belong to a team.");
            }

            if (!request.FromTeamQueue && task.IsTeamTask)
            {
                throw new TaskNotInQueueException("The task belongs to a team.");
            }
        }

        if (request.FromTeamQueue && !task.IsHeldBy(request.UserId))
        {
            // The task belongs to a team, and only an officer of that team may take it
            // out of its queue: the queue of a team is the queue of its members.
            var memberships = await groups.GetEffectiveGroupMembershipsAsync(
                request.TenantId,
                request.UserId,
                cancellationToken);

            if (task.AssigneeGroupId is not { } team || !memberships.Contains(team))
            {
                throw new TaskNotInQueueException("The task does not belong to a team of the caller.");
            }
        }

        var now = clock.UtcNow;

        task.Claim(request.UserId, now);

        await repository.SaveAsync(task, cancellationToken);

        return new ClaimTaskResponse(TaskView.Of(task, now, slaPolicy));
    }
}
