using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Continues a suspended instance, optionally delivering a signal to the engine.
/// </summary>
public sealed record ResumeWorkflowRequest
    : IRequest<ResumeWorkflowResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid InstanceId { get; init; }

    /// <summary>Signal delivered to the engine, e.g. "approved".</summary>
    public string? Signal { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Instance.Resume";

    public string ResourceType => "WorkflowInstance";

    public string ResourceId => InstanceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowInstanceAdvance.Value;

    public ResourceScope Scope => ResourceScope.WorkflowInstance;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (InstanceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(InstanceId), "An instance is required.");
        }
    }
}

public sealed record ResumeWorkflowResponse(Guid InstanceId, WorkflowStatus Status);

public sealed class ResumeWorkflowHandler(
    IWorkflowRepository repository,
    EngineDriveCoordinator drives,
    IClock clock)
    : IRequestHandler<ResumeWorkflowRequest, ResumeWorkflowResponse>
{
    public async Task<ResumeWorkflowResponse> HandleAsync(
        ResumeWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var instance = await repository.GetInstanceAsync(request.InstanceId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Workflow instance {request.InstanceId} does not exist.");

        // The instance belongs to a tenant: it is not the caller's to touch, and the
        // permission of the caller says nothing about it.
        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(instance.Id, "WorkflowInstance", instance.TenantId),
            request);

        if (instance.Status == WorkflowStatus.WaitingForApproval)
        {
            throw new DomainConflictException(
                $"Workflow instance {instance.Id} is waiting for approval and cannot be resumed directly.");
        }

        // A workflow that has ended cannot be resumed: the engine would not run it again.
        if (WorkflowStateMachine.IsTerminal(instance.Status))
        {
            throw new DomainConflictException(
                $"Workflow instance {instance.Id} is in terminal state {instance.Status} and cannot be resumed.");
        }

        if (instance.Status == WorkflowStatus.Suspended)
        {
            instance.Resume(clock.UtcNow);
        }

        // The row is written before the engine is driven: a request that lost the race
        // against another one is refused here, and it never drives a workflow that another
        // request has already moved on.
        await repository.SaveInstanceAsync(instance, cancellationToken);

        // The decision of the platform is committed first, and the engine is driven
        // afterwards: the engine writes its own tables with its own transaction, and a
        // commit that was refused after the engine ran left the two apart.
        await drives.DriveAsync(
            instance,
            PendingEngineDrive.Resume(request.Signal ?? string.Empty, clock.UtcNow),
            cancellationToken);

        return new ResumeWorkflowResponse(instance.Id, instance.Status);
    }
}
