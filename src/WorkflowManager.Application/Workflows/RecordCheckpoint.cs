using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Stores a resumable snapshot of a workflow instance.
/// </summary>
public sealed record RecordCheckpointRequest
    : IRequest<RecordCheckpointResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid InstanceId { get; init; }

    public string StepKey { get; init; } = string.Empty;

    public int Sequence { get; init; }

    public string? StatePayload { get; init; }

    /// <summary>Opaque engine bookmark that lets the workflow continue where it stopped.</summary>
    public string? EngineBookmark { get; init; }

    public bool IsResumable { get; init; } = true;

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Checkpoint.Record";

    public string ResourceType => "WorkflowInstance";

    public string ResourceId => InstanceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowInstanceAdvance.Value;

    public ResourceScope Scope => ResourceScope.WorkflowInstance;

    /// <summary>
    /// The record says which step was checkpointed and whether the workflow can go on
    /// from there. The state itself is the workflow's own data.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["stepKey"] = StepKey,
            ["sequence"] = Sequence.ToString(CultureInfo.InvariantCulture),
            ["isResumable"] = IsResumable ? "yes" : "no",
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

        if (Sequence < 0)
        {
            yield return new ValidationFailure(nameof(Sequence), "A checkpoint sequence cannot be negative.");
        }
    }
}

public sealed record RecordCheckpointResponse(Guid CheckpointId, Guid InstanceId);

public sealed class RecordCheckpointHandler(
    IWorkflowRepository repository,
    ICheckpointRepository checkpointRepository,
    IClock clock,
    DomainEventOutbox outbox)
    : IRequestHandler<RecordCheckpointRequest, RecordCheckpointResponse>
{
    public async Task<RecordCheckpointResponse> HandleAsync(
        RecordCheckpointRequest request,
        CancellationToken cancellationToken)
    {
        var instance = await repository.GetInstanceAsync(request.InstanceId, cancellationToken)
            ?? throw new InvalidOperationException($"Workflow instance {request.InstanceId} does not exist.");

        // The instance belongs to a tenant: a checkpoint of another tenant is not the
        // caller's to write, and the permission of the caller says nothing about it.
        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(instance.Id, "WorkflowInstance", instance.TenantId),
            request);

        var checkpoint = Checkpoint.Create(
            instance.Id,
            request.StepKey,
            request.Sequence,
            request.StatePayload,
            request.EngineBookmark,
            request.IsResumable,
            clock.UtcNow);

        instance.RecordCheckpoint(checkpoint, clock.UtcNow);

        await outbox.PublishAsync(instance, instance.TenantId, instance.CorrelationId, clock.UtcNow, cancellationToken);

        await checkpointRepository.AddAsync(checkpoint, cancellationToken);
        await repository.SaveInstanceAsync(instance, cancellationToken);

        return new RecordCheckpointResponse(checkpoint.Id, instance.Id);
    }
}
