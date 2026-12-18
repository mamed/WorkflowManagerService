using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Approvals;

/// <summary>
/// Lists the gates the caller may act on: the ones assigned to the user and the ones
/// assigned to a group the user belongs to.
/// </summary>
public sealed record ListPendingApprovalsRequest
    : IRequest<ListPendingApprovalsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    /// <summary>
    /// The page the caller asks for. The page number starts at 1 and the size of a page is
    /// bounded; a value outside the bounds is brought inside them.
    /// </summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "Workflow.Approval.Read";

    public string ResourceType => "ApprovalTask";

    public string ResourceId => "pending";

    public string RequiredPermission => PermissionKey.WorkflowApprovalDecide.Value;

    public ResourceScope Scope => ResourceScope.ApprovalTask;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record ApprovalTaskView(
    Guid Id,
    Guid InstanceId,
    string StepKey,
    string? AssignedUserId,
    string? AssignedGroupId,
    ApprovalStatus Status,
    string? DecisionNotes,
    string? DecidedByUserId,
    DateTimeOffset? DecidedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    string? DelegatedByUserId);

public sealed record ListPendingApprovalsResponse(
    IReadOnlyList<ApprovalTaskView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListPendingApprovalsHandler(
    IApprovalRepository approvalRepository,
    IUserGroupRepository userGroupRepository,
    IActorContext actorContext)
    : IRequestHandler<ListPendingApprovalsRequest, ListPendingApprovalsResponse>
{
    public async Task<ListPendingApprovalsResponse> HandleAsync(
        ListPendingApprovalsRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var userId = actorContext.UserId ?? string.Empty;

        var memberships = await userGroupRepository.GetEffectiveGroupMembershipsAsync(
            request.TenantId,
            userId,
            cancellationToken);

        // The groups are part of the question: the repository asks for the gates of the
        // user and of the groups in one query, so a user who belongs to many groups does
        // not cost one query per group.
        var tasks = await approvalRepository.ListPendingForUserAndGroupsAsync(
            request.TenantId,
            userId,
            memberships,
            page,
            cancellationToken);

        var total = await approvalRepository.CountPendingForUserAndGroupsAsync(
            request.TenantId,
            userId,
            memberships,
            cancellationToken);

        var items = tasks
            .Select(task => new ApprovalTaskView(
                task.Id,
                task.InstanceId,
                task.StepKey,
                task.AssignedUserId,
                task.AssignedGroupId,
                task.Status,
                task.DecisionNotes,
                task.DecidedByUserId,
                task.DecidedAtUtc,
                task.CreatedAtUtc,
                task.ExpiresAtUtc,
                task.DelegatedByUserId))
            .ToArray();

        return new ListPendingApprovalsResponse(
            items,
            page.PageNumber,
            page.PageSize,
            total);
    }
}
