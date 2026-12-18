using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Security;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Starts an instance of a workflow definition on behalf of an upper domain system.
/// </summary>
public sealed record StartWorkflowRequest
    : IRequest<StartWorkflowResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid DefinitionId { get; init; }

    /// <summary>Groups every record produced by this run. Defaults to the request correlation id.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Type of the owning entity in the calling system, e.g. "Task".</summary>
    public string? ExternalEntityType { get; init; }

    /// <summary>Identifier of the owning entity in the calling system, e.g. "1042".</summary>
    public string? ExternalEntityId { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Instance.Start";

    public string ResourceType => "WorkflowDefinition";

    public string ResourceId => DefinitionId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowInstanceStart.Value;

    public ResourceScope Scope => ResourceScope.WorkflowDefinition;

    /// <summary>
    /// The record says what was started: the definition, the correlation and the entity of
    /// the upper system the workflow runs for.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["definitionId"] = DefinitionId.ToString(),
            ["correlationId"] = CorrelationId ?? string.Empty,
            ["externalEntity"] = string.IsNullOrWhiteSpace(ExternalEntityType)
                ? string.Empty
                : $"{ExternalEntityType}:{ExternalEntityId}",
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (DefinitionId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(DefinitionId), "A definition is required.");
        }

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record StartWorkflowResponse(Guid InstanceId, WorkflowStatus Status, string CorrelationId);

public sealed class StartWorkflowHandler(
    IWorkflowRepository repository,
    IWorkflowEngineAdapter engine,
    IActorContext actorContext,
    IClock clock,
    DomainEventOutbox outbox,
    RequestCompensation compensation)
    : IRequestHandler<StartWorkflowRequest, StartWorkflowResponse>
{
    public async Task<StartWorkflowResponse> HandleAsync(
        StartWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var definition = await repository.GetDefinitionAsync(request.DefinitionId, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Workflow definition {request.DefinitionId} does not exist.");

        // The definition belongs to a tenant: a definition of another tenant is not the
        // caller's to start, and the permission of the caller says nothing about it.
        TenantOwnershipGuard.EnsureSameTenant(
            OwnedResource.For(definition.Id, "WorkflowDefinition", definition.TenantId),
            request);

        if (!definition.IsActive)
        {
            throw new InvalidOperationException(
                $"Workflow definition {definition.Id} is not active and cannot be started.");
        }

        var correlationId = string.IsNullOrWhiteSpace(request.CorrelationId)
            ? actorContext.CorrelationId
            : request.CorrelationId.Trim();

        var instance = WorkflowInstance.Create(
            definition,
            initiatedByUserId: actorContext.UserId ?? "system",
            correlationId,
            request.ExternalEntityType,
            request.ExternalEntityId,
            clock.UtcNow);

        instance.Start(clock.UtcNow);

        await outbox.PublishAsync(instance, instance.TenantId, instance.CorrelationId, clock.UtcNow, cancellationToken);

        // The engine starts first: the id of the workflow it starts is kept with the
        // instance, so the workflow can be continued later.
        var engineInstanceId = await engine.StartAsync(definition, instance, cancellationToken);
        instance.AttachEngineInstance(engineInstanceId);

        // The engine keeps its own tables and writes them with its own transaction, so its
        // workflow is alive while the platform's row is not written yet. When the request
        // does not go through, that workflow would wait for a step that is never coming,
        // so it is stopped.
        compensation.Add(_ => engine.CancelAsync(
            instance,
            "The platform's transaction did not commit.",
            CancellationToken.None));

        await repository.SaveInstanceAsync(instance, cancellationToken);

        return new StartWorkflowResponse(instance.Id, instance.Status, instance.CorrelationId);
    }
}
