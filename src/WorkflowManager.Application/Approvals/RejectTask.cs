using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Approvals;

/// <summary>
/// Rejects a gate. A rejection fails the parent workflow instance.
/// </summary>
public sealed record RejectTaskRequest
    : IRequest<RejectTaskResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid ApprovalTaskId { get; init; }

    public string? Notes { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Approval.Decide";

    public string ResourceType => "ApprovalTask";

    public string ResourceId => ApprovalTaskId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowApprovalDecide.Value;

    public ResourceScope Scope => ResourceScope.ApprovalTask;

    /// <summary>
    /// The record says that the gate was rejected. The notes are the decision maker's
    /// words and do not belong in the record.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["decision"] = "rejected",
            ["notesLength"] = (Notes?.Length ?? 0).ToString(CultureInfo.InvariantCulture),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (ApprovalTaskId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(ApprovalTaskId), "An approval task is required.");
        }
    }
}

public sealed record RejectTaskResponse(Guid ApprovalTaskId, ApprovalStatus Status, Guid InstanceId, WorkflowStatus InstanceStatus);

public sealed class RejectTaskHandler(
    IApprovalRepository approvalRepository,
    IWorkflowRepository repository,
    EngineDriveCoordinator drives,
    ApprovalAssigneePolicy assigneePolicy,
    IActorContext actorContext,
    IClock clock,
    DomainEventOutbox outbox)
    : IRequestHandler<RejectTaskRequest, RejectTaskResponse>
{
    public async Task<RejectTaskResponse> HandleAsync(
        RejectTaskRequest request,
        CancellationToken cancellationToken)
    {
        var task = await approvalRepository.GetAsync(request.ApprovalTaskId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Approval task {request.ApprovalTaskId} does not exist.");

        // A gate carries no tenant of its own: the instance it waits on carries it, and the
        // gate belongs to the tenant of that instance.
        var instance = await repository.GetInstanceAsync(task.InstanceId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Workflow instance {task.InstanceId} does not exist.");

        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(instance.Id, "WorkflowInstance", instance.TenantId),
            request);

        // Rejecting a gate is the same decision as approving it: the gate belongs to the
        // assignee or to the assigned group, and nobody else.
        await assigneePolicy.EnsureMayDecideAsync(task, instance.TenantId, cancellationToken);

        task.Reject(
            actorContext.UserId ?? "system",
            request.Notes,
            clock.UtcNow,
            tenantId: instance.TenantId,
            correlationId: instance.CorrelationId);

        await outbox.PublishAsync(task, instance.TenantId, instance.CorrelationId, clock.UtcNow, cancellationToken);

        // A rejected gate ends the workflow: the instance fails with the reason recorded.
        if (instance.Status == WorkflowStatus.WaitingForApproval)
        {
            instance.Fail(
                request.Notes ?? $"Approval {task.Id} was rejected.",
                clock.UtcNow);
        }

        // The failure raised its own event; it goes out with the state change.
        await outbox.PublishAsync(
            instance,
            instance.TenantId,
            instance.CorrelationId,
            clock.UtcNow,
            cancellationToken);

        // The engine's workflow waits for the platform's steps, and those steps are not
        // coming: without this the engine's workflow would run for ever. The workflow of
        // the engine is stopped after the decision of the platform is committed.
        await approvalRepository.SaveAsync(task, cancellationToken);
        await repository.SaveInstanceAsync(instance, cancellationToken);

        await drives.DriveAsync(
            instance,
            PendingEngineDrive.Stop(instance.FailureReason, clock.UtcNow),
            cancellationToken);

        return new RejectTaskResponse(task.Id, task.Status, instance.Id, instance.Status);
    }
}
