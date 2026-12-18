using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// How a workflow instance stands against its service level.
/// </summary>
public enum SlaState
{
    Unknown = 0,
    OnTrack = 1,
    AtRisk = 2,
    Breached = 3,
    Finished = 4,
}

/// <summary>
/// Reads the state of an instance in the shape a mobile client shows it.
/// </summary>
public sealed record GetWorkflowSnapshotRequest
    : IRequest<GetWorkflowSnapshotResponse>, IValidatableRequest, IAuthorizableRequest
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

public sealed record GetWorkflowSnapshotResponse(
    Guid InstanceId,
    Core.Workflows.WorkflowStatus Status,
    string CurrentStepKey,
    string? ExternalEntityType,
    string? ExternalEntityId,
    string? FailureReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? DueAtUtc,
    SlaState Sla);

public sealed class GetWorkflowSnapshotHandler(
    IWorkflowRepository repository,
    IClock clock)
    : IRequestHandler<GetWorkflowSnapshotRequest, GetWorkflowSnapshotResponse>
{
    /// <summary>
    /// How close to the due date an instance is before it counts as at risk.
    /// </summary>
    private static readonly TimeSpan AtRiskWindow = TimeSpan.FromHours(4);

    public async Task<GetWorkflowSnapshotResponse> HandleAsync(
        GetWorkflowSnapshotRequest request,
        CancellationToken cancellationToken)
    {
        var instance = await repository.GetInstanceAsync(request.InstanceId, cancellationToken)
            ?? throw new KeyNotFoundException($"The workflow instance {request.InstanceId} does not exist.");

        // The instance belongs to a tenant: it is not the caller's to touch, and the
        // permission of the caller says nothing about it.
        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(instance.Id, "WorkflowInstance", instance.TenantId),
            request);

        return new GetWorkflowSnapshotResponse(
            instance.Id,
            instance.Status,
            instance.CurrentStepKey,
            instance.ExternalEntityType,
            instance.ExternalEntityId,
            instance.FailureReason,
            instance.CreatedAtUtc,
            instance.CompletedAtUtc,
            instance.DueAtUtc,
            SlaOf(instance, clock.UtcNow));
    }

    private static SlaState SlaOf(Core.Workflows.WorkflowInstance instance, DateTimeOffset now)
    {
        if (instance.Status is Core.Workflows.WorkflowStatus.Completed
            or Core.Workflows.WorkflowStatus.Failed
            or Core.Workflows.WorkflowStatus.Cancelled)
        {
            return SlaState.Finished;
        }

        if (instance.DueAtUtc is not { } due)
        {
            return SlaState.Unknown;
        }

        if (now > due)
        {
            return SlaState.Breached;
        }

        return due - now <= AtRiskWindow ? SlaState.AtRisk : SlaState.OnTrack;
    }
}
