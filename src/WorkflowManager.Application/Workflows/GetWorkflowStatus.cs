using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Reads the current state of a workflow instance.
/// </summary>
public sealed record GetWorkflowStatusRequest
    : IRequest<GetWorkflowStatusResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid InstanceId { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Instance.Read";

    public string ResourceType => "WorkflowInstance";

    public string ResourceId => InstanceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowInstanceRead.Value;

    public ResourceScope Scope => ResourceScope.WorkflowInstance;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (InstanceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(InstanceId), "An instance is required.");
        }
    }
}

public sealed record GetWorkflowStatusResponse(
    Guid InstanceId,
    Guid DefinitionId,
    int DefinitionVersion,
    WorkflowStatus Status,
    string CurrentStepKey,
    string CorrelationId,
    string? ExternalEntityType,
    string? ExternalEntityId,
    string InitiatedByUserId,
    string TenantId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? FailureReason);

public sealed class GetWorkflowStatusHandler(IWorkflowRepository repository)
    : IRequestHandler<GetWorkflowStatusRequest, GetWorkflowStatusResponse>
{
    public async Task<GetWorkflowStatusResponse> HandleAsync(
        GetWorkflowStatusRequest request,
        CancellationToken cancellationToken)
    {
        var instance = await repository.GetInstanceAsync(request.InstanceId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Workflow instance {request.InstanceId} does not exist.");

        // The instance belongs to a tenant: it is not the caller's to touch, and the
        // permission of the caller says nothing about it.
        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(instance.Id, "WorkflowInstance", instance.TenantId),
            request);

        return new GetWorkflowStatusResponse(
            instance.Id,
            instance.DefinitionId,
            instance.DefinitionVersion,
            instance.Status,
            instance.CurrentStepKey,
            instance.CorrelationId,
            instance.ExternalEntityType,
            instance.ExternalEntityId,
            instance.InitiatedByUserId,
            instance.TenantId,
            instance.CreatedAtUtc,
            instance.CompletedAtUtc,
            instance.FailureReason);
    }
}
