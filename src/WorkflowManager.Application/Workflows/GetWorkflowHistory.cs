using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Reads the checkpoint timeline of a workflow instance.
/// </summary>
public sealed record GetWorkflowHistoryRequest
    : IRequest<GetWorkflowHistoryResponse>, IValidatableRequest, IAuthorizableRequest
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

public sealed record WorkflowCheckpointView(
    Guid CheckpointId,
    string StepKey,
    int Sequence,
    bool IsResumable,
    DateTimeOffset CreatedAtUtc);

public sealed record GetWorkflowHistoryResponse(
    Guid InstanceId,
    WorkflowStatus Status,
    IReadOnlyList<WorkflowCheckpointView> Checkpoints);

public sealed class GetWorkflowHistoryHandler(
    IWorkflowRepository repository,
    ICheckpointRepository checkpointRepository)
    : IRequestHandler<GetWorkflowHistoryRequest, GetWorkflowHistoryResponse>
{
    public async Task<GetWorkflowHistoryResponse> HandleAsync(
        GetWorkflowHistoryRequest request,
        CancellationToken cancellationToken)
    {
        var instance = await repository.GetInstanceAsync(request.InstanceId, cancellationToken)
            ?? throw new InvalidOperationException($"Workflow instance {request.InstanceId} does not exist.");

        var checkpoints = await checkpointRepository.ListAsync(instance.Id, cancellationToken);

        // The instance belongs to a tenant: it is not the caller's to touch, and the
        // permission of the caller says nothing about it.
        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(instance.Id, "WorkflowInstance", instance.TenantId),
            request);

        var views = checkpoints
            .OrderBy(checkpoint => checkpoint.Sequence)
            .Select(checkpoint => new WorkflowCheckpointView(
                checkpoint.Id,
                checkpoint.StepKey,
                checkpoint.Sequence,
                checkpoint.IsResumable,
                checkpoint.CreatedAtUtc))
            .ToArray();

        return new GetWorkflowHistoryResponse(instance.Id, instance.Status, views);
    }
}
