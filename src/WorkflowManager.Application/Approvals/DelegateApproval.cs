using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Approvals;

/// <summary>
/// Hands a pending gate to somebody else.
/// </summary>
public sealed record DelegateApprovalRequest
    : IRequest<DelegateApprovalResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid ApprovalTaskId { get; init; }

    public string? NewAssigneeUserId { get; init; }

    public string? NewAssigneeGroupId { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Approval.Delegate";

    public string ResourceType => "ApprovalTask";

    public string ResourceId => ApprovalTaskId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowApprovalDecide.Value;

    public ResourceScope Scope => ResourceScope.ApprovalTask;

    /// <summary>
    /// The record says that the gate was handed to somebody else.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["decision"] = "delegated",
            ["newAssigneeUserId"] = NewAssigneeUserId ?? string.Empty,
            ["newAssigneeGroupId"] = NewAssigneeGroupId ?? string.Empty,
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (ApprovalTaskId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(ApprovalTaskId), "An approval task is required.");
        }

        if (string.IsNullOrWhiteSpace(NewAssigneeUserId) && string.IsNullOrWhiteSpace(NewAssigneeGroupId))
        {
            yield return new ValidationFailure(nameof(NewAssigneeUserId), "A new assignee is required.");
        }
    }
}

public sealed record DelegateApprovalResponse(Guid ApprovalTaskId, string? AssignedUserId, string? AssignedGroupId);

public sealed class DelegateApprovalHandler(
    IApprovalRepository approvalRepository,
    IActorContext actorContext,
    IClock clock)
    : IRequestHandler<DelegateApprovalRequest, DelegateApprovalResponse>
{
    public async Task<DelegateApprovalResponse> HandleAsync(
        DelegateApprovalRequest request,
        CancellationToken cancellationToken)
    {
        var task = await approvalRepository.GetAsync(request.ApprovalTaskId, cancellationToken)
            ?? throw new InvalidOperationException($"Approval task {request.ApprovalTaskId} does not exist.");

        task.Delegate(
            request.NewAssigneeUserId,
            request.NewAssigneeGroupId,
            actorContext.UserId ?? "system",
            clock.UtcNow);

        await approvalRepository.SaveAsync(task, cancellationToken);

        return new DelegateApprovalResponse(task.Id, task.AssignedUserId, task.AssignedGroupId);
    }
}
