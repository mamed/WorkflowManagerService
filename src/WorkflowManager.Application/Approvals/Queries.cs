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

public sealed record ListPendingApprovalsResponse(IReadOnlyList<ApprovalTaskView> Items);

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
        var userId = actorContext.UserId ?? string.Empty;

        var forUser = await approvalRepository.ListPendingForUserAsync(
            request.TenantId,
            userId,
            cancellationToken);

        var memberships = await userGroupRepository.GetEffectiveGroupMembershipsAsync(
            request.TenantId,
            userId,
            cancellationToken);

        var forGroups = new List<ApprovalTask>();
        foreach (var groupId in memberships)
        {
            forGroups.AddRange(await approvalRepository.ListPendingForGroupAsync(
                request.TenantId,
                groupId,
                cancellationToken));
        }

        var items = forUser
            .Concat(forGroups)
            .DistinctBy(task => task.Id)
            .OrderBy(task => task.CreatedAtUtc)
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

        return new ListPendingApprovalsResponse(items);
    }
}
