using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// Reads a page of the approvals that wait for the caller.
/// </summary>
/// <remarks>
/// The queue of the officer holds the stages that were not decided yet and that name the
/// officer. A stage that is not open yet - the stage after one that was not satisfied -
/// is in the queue as well: the officer sees what waits for him, and the decision on a
/// stage that is not open is refused by the rule of the stages.
/// </remarks>
public sealed record ListApprovalsRequest
    : IRequest<ListApprovalsResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller whose approvals are read.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>
    /// Whether the stages of a level the caller may not see by default are part of the
    /// page.
    /// </summary>
    public bool IncludeRestricted { get; init; }

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "approval.listed";

    public string ResourceType => "ApprovalStep";

    /// <summary>The list is about the caller, so the caller is the resource of it.</summary>
    public string ResourceId => UserId;

    public string RequiredPermission => PermissionKey.WorkflowApprovalDecide.Value;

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

/// <summary>A page of the approvals that wait for the caller.</summary>
public sealed record ListApprovalsResponse(
    IReadOnlyList<ApprovalStepView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads a page of the approvals that wait for the caller.
/// </summary>
public sealed class ListApprovalsHandler(
    IApprovalStepRepository repository,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ListApprovalsRequest, ListApprovalsResponse>
{
    public async Task<ListApprovalsResponse> HandleAsync(
        ListApprovalsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.IncludeRestricted)
        {
            await TaskClearance.EnsureClearedAsync(
                aclEvaluator,
                request.UserId,
                request.TenantId,
                "ApprovalStep",
                TaskQueues.OfTheApprovals,
                cancellationToken);
        }

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var items = await repository.ListPendingForApproverAsync(
            request.UserId,
            request.TenantId,
            request.IncludeRestricted,
            page,
            cancellationToken);

        var total = await repository.CountPendingForApproverAsync(
            request.UserId,
            request.TenantId,
            request.IncludeRestricted,
            cancellationToken);

        return new ListApprovalsResponse(
            items.Select(ApprovalStepView.Of).ToArray(),
            page.PageNumber,
            page.PageSize,
            total);
    }
}
