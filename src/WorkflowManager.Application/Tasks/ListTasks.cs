using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// Reads a page of the queue of the caller.
/// </summary>
/// <remarks>
/// The queue of the officer holds the tasks nobody holds and the ones the officer holds.
/// The tasks of a team are not in it: they are in the queue of the team, and an officer
/// of the team takes one out of it.
/// </remarks>
public sealed record ListTasksRequest
    : TaskRequestBase, IRequest<ListTasksResponse>, IAuthorizableRequest
{
    /// <summary>
    /// Whether the tasks of a level the caller may not see by default are part of the
    /// page.
    /// </summary>
    public bool IncludeRestricted { get; init; }

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "task.listed";

    public string ResourceType => "Task";

    /// <summary>The list is about the caller, so the caller is the resource of it.</summary>
    public string ResourceId => UserId;

    public string RequiredPermission => PermissionKey.WorkflowTaskRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn() =>
        [];
}

/// <summary>A page of the queue of the caller.</summary>
public sealed record ListTasksResponse(
    IReadOnlyList<TaskView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads a page of the queue of the caller.
/// </summary>
public sealed class ListTasksHandler(
    ICmsTaskRepository repository,
    IAclEvaluator aclEvaluator,
    TaskSlaPolicy slaPolicy,
    IClock clock)
    : IRequestHandler<ListTasksRequest, ListTasksResponse>
{
    public async Task<ListTasksResponse> HandleAsync(
        ListTasksRequest request,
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
                TaskQueues.OfTheOfficer,
                cancellationToken);
        }

        var page = new PageRequest(request.PageNumber, request.PageSize);
        var now = clock.UtcNow;

        var result = await repository.ListForCallerAsync(
            request.UserId,
            request.TenantId,
            request.IncludeRestricted,
            page,
            cancellationToken);

        return new ListTasksResponse(
            result.Items.Select(task => TaskView.Of(task, now, slaPolicy)).ToArray(),
            page.PageNumber,
            page.PageSize,
            result.Total);
    }
}
