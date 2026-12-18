using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Approvals;

/// <summary>
/// Raises a human-in-the-loop gate and parks the workflow instance on it.
/// </summary>
public sealed record RequestApprovalRequest
    : IRequest<RequestApprovalResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public string? AssignedUserId { get; init; }

    public string? AssignedGroupId { get; init; }

    public DateTimeOffset? ExpiresAtUtc { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Approval.Request";

    public string ResourceType => "WorkflowInstance";

    public string ResourceId => InstanceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowApprovalRequest.Value;

    public ResourceScope Scope => ResourceScope.WorkflowInstance;

    /// <summary>
    /// The record says which step waits and who has to answer.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["stepKey"] = StepKey,
            ["assignedUserId"] = AssignedUserId ?? string.Empty,
            ["assignedGroupId"] = AssignedGroupId ?? string.Empty,
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (InstanceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(InstanceId), "An instance is required.");
        }

        if (string.IsNullOrWhiteSpace(StepKey))
        {
            yield return new ValidationFailure(nameof(StepKey), "A step key is required.");
        }

        if (string.IsNullOrWhiteSpace(AssignedUserId) && string.IsNullOrWhiteSpace(AssignedGroupId))
        {
            yield return new ValidationFailure(nameof(AssignedUserId), "An assignee is required.");
        }
    }
}

public sealed record RequestApprovalResponse(Guid ApprovalTaskId, Guid InstanceId, ApprovalStatus Status);

public sealed class RequestApprovalHandler(
    IWorkflowRepository repository,
    IApprovalRepository approvalRepository,
    IClock clock,
    DomainEventOutbox outbox)
    : IRequestHandler<RequestApprovalRequest, RequestApprovalResponse>
{
    public async Task<RequestApprovalResponse> HandleAsync(
        RequestApprovalRequest request,
        CancellationToken cancellationToken)
    {
        var instance = await repository.GetInstanceAsync(request.InstanceId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Workflow instance {request.InstanceId} does not exist.");

        // The instance belongs to a tenant: a gate of another tenant is not the caller's
        // to raise, and the permission of the caller says nothing about it.
        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(instance.Id, "WorkflowInstance", instance.TenantId),
            request);

        var task = ApprovalTask.Request(
            instance.Id,
            request.StepKey,
            request.AssignedUserId,
            request.AssignedGroupId,
            clock.UtcNow,
            request.ExpiresAtUtc);

        instance.RequestApproval(task, clock.UtcNow);

        await outbox.PublishAsync(instance, instance.TenantId, instance.CorrelationId, clock.UtcNow, cancellationToken);

        await approvalRepository.SaveAsync(task, cancellationToken);
        await repository.SaveInstanceAsync(instance, cancellationToken);

        return new RequestApprovalResponse(task.Id, instance.Id, task.Status);
    }
}
