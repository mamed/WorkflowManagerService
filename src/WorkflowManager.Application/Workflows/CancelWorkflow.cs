using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Cancels a running workflow: it will not run on.
/// </summary>
/// <remarks>
/// The platform's own steps drive a workflow, and a workflow that is not wanted any more
/// has to be able to end. The workflow of the engine is stopped with it: it waits for a
/// step that is not coming.
/// </remarks>
public sealed record CancelWorkflowRequest
    : IRequest<CancelWorkflowResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid InstanceId { get; init; }

    /// <summary>Why the workflow was cancelled.</summary>
    public string? Reason { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Instance.Cancel";

    public string ResourceType => "WorkflowInstance";

    public string ResourceId => InstanceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowInstanceCancel.Value;

    public ResourceScope Scope => ResourceScope.WorkflowInstance;

    /// <summary>
    /// The record says that the workflow was cancelled. The reason is the caller's words
    /// and does not belong in the record.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["decision"] = "cancelled",
            ["reasonLength"] = (Reason?.Length ?? 0).ToString(CultureInfo.InvariantCulture),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (InstanceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(InstanceId), "An instance is required.");
        }
    }
}

public sealed record CancelWorkflowResponse(Guid InstanceId, WorkflowStatus Status, string? Reason);

public sealed class CancelWorkflowHandler(
    IWorkflowRepository repository,
    IApprovalRepository approvalRepository,
    EngineDriveCoordinator drives,
    DomainEventOutbox outbox,
    IClock clock)
    : IRequestHandler<CancelWorkflowRequest, CancelWorkflowResponse>
{
    public async Task<CancelWorkflowResponse> HandleAsync(
        CancelWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var instance = await repository.GetInstanceAsync(request.InstanceId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Workflow instance {request.InstanceId} does not exist.");

        var now = clock.UtcNow;

        // The instance belongs to a tenant: it is not the caller's to touch, and the
        // permission of the caller says nothing about it.
        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(instance.Id, "WorkflowInstance", instance.TenantId),
            request);

        var reason = string.IsNullOrWhiteSpace(request.Reason)
            ? "The workflow was cancelled."
            : request.Reason.Trim();

        instance.Cancel(reason, now);

        // The gates that wait for the workflow end with it: a gate that waits for a
        // workflow that will not run on is a gate nobody may act on any more. The gates
        // are ended in the same unit of work as the workflow itself.
        var pending = await approvalRepository.ListPendingByInstanceAsync(
            instance.TenantId,
            instance.Id,
            cancellationToken);

        foreach (var task in pending)
        {
            task.Cancel(reason, now, instance.TenantId, instance.CorrelationId);

            // The end of the gate is reported like every other end: the clients keep a
            // queue of the gates they may act on.
            await outbox.PublishAsync(task, instance.TenantId, instance.CorrelationId, now, cancellationToken);

            await approvalRepository.SaveAsync(task, cancellationToken);
        }

        // The transition raised its own event; it goes out with the state change.
        await outbox.PublishAsync(instance, instance.TenantId, instance.CorrelationId, now, cancellationToken);

        await repository.SaveInstanceAsync(instance, cancellationToken);

        // The decision of the platform is committed first, and the engine is driven
        // afterwards: the engine writes its own tables with its own transaction, and a
        // commit that was refused after the engine was stopped left the two apart. The
        // workflow of the engine is stopped with it: it waits for a step that is not
        // coming.
        await drives.DriveAsync(
            instance,
            PendingEngineDrive.Stop(reason, now),
            cancellationToken);

        return new CancelWorkflowResponse(instance.Id, instance.Status, reason);
    }
}
