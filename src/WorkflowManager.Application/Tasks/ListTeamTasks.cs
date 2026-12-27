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
    : CallerRequestBase, IRequest<ListTeamTasksResponse>, IAuthorizableRequest
{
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

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn() =>
        [];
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
