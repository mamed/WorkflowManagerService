using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Application.Workflows;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Approvals;

/// <summary>
/// Approves a gate and lets the parent workflow continue.
/// </summary>
public sealed record ApproveTaskRequest
    : IRequest<ApproveTaskResponse>, IValidatableRequest, IAuthorizableRequest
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
    /// The record says that the gate was approved. The notes are the decision maker's
    /// words and do not belong in the record.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["decision"] = "approved",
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

public sealed record ApproveTaskResponse(
    Guid ApprovalTaskId,
    ApprovalStatus Status,
    Guid InstanceId,
    WorkflowStatus InstanceStatus);

public sealed class ApproveTaskHandler(
    IApprovalRepository approvalRepository,
    IWorkflowRepository repository,
    IWorkflowEngineAdapter engine,
    EngineOutcomeReconciler reconciler,
    ApprovalAssigneePolicy assigneePolicy,
    IActorContext actorContext,
    IClock clock,
    DomainEventOutbox outbox,
    IUnitOfWork unitOfWork)
    : IRequestHandler<ApproveTaskRequest, ApproveTaskResponse>
{
    public async Task<ApproveTaskResponse> HandleAsync(
        ApproveTaskRequest request,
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

        await assigneePolicy.EnsureMayDecideAsync(task, instance.TenantId, cancellationToken);

        task.Approve(
            actorContext.UserId ?? "system",
            request.Notes,
            clock.UtcNow,
            tenantId: instance.TenantId,
            correlationId: instance.CorrelationId);

        await outbox.PublishAsync(task, instance.TenantId, instance.CorrelationId, clock.UtcNow, cancellationToken);

        // An approval releases the instance; the engine decides what happens next.
        if (instance.Status == WorkflowStatus.WaitingForApproval)
        {
            instance.Resume(clock.UtcNow);
        }

        // The rows are written before the engine is driven: a request that lost the race
        // against another one is refused here, and it never drives a workflow that another
        // request has already moved on.
        await approvalRepository.SaveAsync(task, cancellationToken);
        await repository.SaveInstanceAsync(instance, cancellationToken);
        await unitOfWork.FlushAsync(cancellationToken);

        var outcome = await engine.ResumeAsync(instance, "approved", cancellationToken);

        // The engine decides whether the workflow runs on or ends; the platform follows it.
        await reconciler.ApplyAsync(instance, outcome, cancellationToken);

        return new ApproveTaskResponse(task.Id, task.Status, instance.Id, instance.Status);
    }
}
