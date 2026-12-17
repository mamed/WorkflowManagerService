using System.Globalization;
using WorkflowManager.Application.Requests;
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
    IUserGroupRepository userGroupRepository,
    IWorkflowEngineAdapter engine,
    EngineOutcomeReconciler reconciler,
    IActorContext actorContext,
    IClock clock,
    DomainEventOutbox outbox)
    : IRequestHandler<ApproveTaskRequest, ApproveTaskResponse>
{
    public async Task<ApproveTaskResponse> HandleAsync(
        ApproveTaskRequest request,
        CancellationToken cancellationToken)
    {
        var task = await approvalRepository.GetAsync(request.ApprovalTaskId, cancellationToken)
            ?? throw new InvalidOperationException($"Approval task {request.ApprovalTaskId} does not exist.");

        await EnsureMayDecide(task, cancellationToken);

        task.Approve(actorContext.UserId ?? "system", request.Notes, clock.UtcNow);

        var instance = await repository.GetInstanceAsync(task.InstanceId, cancellationToken)
            ?? throw new InvalidOperationException($"Workflow instance {task.InstanceId} does not exist.");

        await outbox.PublishAsync(task, instance.TenantId, instance.CorrelationId, clock.UtcNow, cancellationToken);

        // An approval releases the instance; the engine decides what happens next.
        if (instance.Status == WorkflowStatus.WaitingForApproval)
        {
            instance.Resume(clock.UtcNow);
        }

        var outcome = await engine.ResumeAsync(instance, "approved", cancellationToken);

        // The engine decides whether the workflow runs on or ends; the platform follows it.
        await reconciler.ApplyAsync(instance, outcome, cancellationToken);

        await approvalRepository.SaveAsync(task, cancellationToken);

        return new ApproveTaskResponse(task.Id, task.Status, instance.Id, instance.Status);
    }

    private async Task EnsureMayDecide(ApprovalTask task, CancellationToken cancellationToken)
    {
        var actorId = actorContext.UserId;
        if (string.IsNullOrWhiteSpace(actorId))
        {
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowApprovalDecide.Value,
                "ApprovalTask",
                task.Id.ToString());
        }

        if (!string.IsNullOrWhiteSpace(task.AssignedUserId) &&
            string.Equals(task.AssignedUserId, actorId, StringComparison.Ordinal))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(task.AssignedGroupId))
        {
            var memberships = await userGroupRepository.GetEffectiveGroupMembershipsAsync(
                actorId,
                cancellationToken);

            if (memberships.Contains(task.AssignedGroupId))
            {
                return;
            }
        }

        throw new AuthorizationDeniedException(
            PermissionKey.WorkflowApprovalDecide.Value,
            "ApprovalTask",
            task.Id.ToString());
    }
}
