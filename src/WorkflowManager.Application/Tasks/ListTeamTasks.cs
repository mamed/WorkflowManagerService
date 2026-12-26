using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// Reads a page of the queue of the teams of the caller.
/// </summary>
/// <remarks>
/// The queue of a team holds the tasks the team was given, and the ones a member of the
/// team already holds. A caller that belongs to no team has no team queue: the page is
/// empty, and not a list of everything.
/// </remarks>
public sealed record ListTeamTasksRequest
    : IRequest<ListTeamTasksResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller whose teams are read.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>
    /// Whether the tasks of a level the caller may not see by default are part of the
    /// page.
    /// </summary>
    public bool IncludeRestricted { get; init; }

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "task.team_listed";

    public string ResourceType => "Task";

    /// <summary>The list is about the caller, so the caller is the resource of it.</summary>
    public string ResourceId => UserId;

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
    }
}

/// <summary>A page of the queue of the teams of the caller.</summary>
public sealed record ListTeamTasksResponse(
    IReadOnlyList<TaskView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads a page of the queue of the teams of the caller.
/// </summary>
public sealed class ListTeamTasksHandler(
    ICmsTaskRepository repository,
    IUserGroupRepository groups,
    IAclEvaluator aclEvaluator,
    TaskSlaPolicy slaPolicy,
    IClock clock)
    : IRequestHandler<ListTeamTasksRequest, ListTeamTasksResponse>
{
    public async Task<ListTeamTasksResponse> HandleAsync(
        ListTeamTasksRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.IncludeRestricted)
        {
            await TaskClearance.EnsureClearedAsync(
                aclEvaluator,
                request.UserId,
                request.TenantId,
                "Task",
                TaskQueues.OfTheTeams,
                cancellationToken);
        }

        var page = new PageRequest(request.PageNumber, request.PageSize);
        var now = clock.UtcNow;

        var memberships = await groups.GetEffectiveGroupMembershipsAsync(
            request.TenantId,
            request.UserId,
            cancellationToken);

        var result = await repository.ListForTeamsAsync(
            memberships,
            request.TenantId,
            request.IncludeRestricted,
            page,
            cancellationToken);

        return new ListTeamTasksResponse(
            result.Items.Select(task => TaskView.Of(task, now, slaPolicy)).ToArray(),
            page.PageNumber,
            page.PageSize,
            result.Total);
    }
}
