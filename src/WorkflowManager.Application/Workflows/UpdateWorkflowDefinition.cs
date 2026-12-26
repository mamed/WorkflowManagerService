using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Publishes a new version of a workflow template. Definitions are versioned, so an update
/// never rewrites a version that running instances already point at; the previous version
/// is deactivated instead.
/// </summary>
public sealed record UpdateWorkflowDefinitionRequest
    : IRequest<UpdateWorkflowDefinitionResponse>, IValidatableRequest, IAuthorizableRequest, IAuditableRequest
{
    public string Key { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string DefinitionPayload { get; init; } = string.Empty;

    /// <summary>
    /// The service level of the workflow, in minutes. It keeps the service level of the
    /// version before when it is not given.
    /// </summary>
    public int? ServiceLevelMinutes { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Definition.Update";

    public string ResourceType => "WorkflowDefinition";

    public string ResourceId => Key;

    public string RequiredPermission => PermissionKey.WorkflowDefinitionWrite.Value;

    public ResourceScope Scope => ResourceScope.WorkflowDefinition;

    /// <summary>
    /// The record says what was published: the key and the size of the payload. The
    /// payload itself is the source of the workflow and does not belong in the record.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["key"] = Key,
            ["payloadLength"] = DefinitionPayload.Length.ToString(CultureInfo.InvariantCulture),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(Key))
        {
            yield return new ValidationFailure(nameof(Key), "A definition key is required.");
        }

        if (string.IsNullOrWhiteSpace(DefinitionPayload))
        {
            yield return new ValidationFailure(nameof(DefinitionPayload), "A definition payload is required.");
        }

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (ServiceLevelMinutes is { } minutes && minutes <= 0)
        {
            yield return new ValidationFailure(
                nameof(ServiceLevelMinutes),
                "The service level has to be a positive number of minutes.");
        }
    }
}

/// <summary>
/// The definition that was published: the whole of it, so the caller reads the same shape
/// the list of the definitions answers with.
/// </summary>
public sealed record UpdateWorkflowDefinitionResponse(WorkflowDefinitionView Definition);

public sealed class UpdateWorkflowDefinitionHandler(
    IWorkflowRepository repository,
    IWorkflowPayloadValidator payloadValidator,
    IClock clock)
    : IRequestHandler<UpdateWorkflowDefinitionRequest, UpdateWorkflowDefinitionResponse>
{
    public async Task<UpdateWorkflowDefinitionResponse> HandleAsync(
        UpdateWorkflowDefinitionRequest request,
        CancellationToken cancellationToken)
    {
        var current = await repository.GetLatestDefinitionByKeyAsync(
            request.Key,
            request.TenantId,
            cancellationToken);

        if (current is null)
        {
            throw new ResourceNotFoundException(
                $"No workflow definition with key '{request.Key}' exists for tenant '{request.TenantId}'.");
        }

        // This route publishes the next version of a definition **of the engine**: it
        // writes a definition that is active, and it writes it without the four eyes.
        // A definition of a custom workflow (§2.1) is published by its own route — the
        // draft waits for the approval of somebody else — and this route may not
        // publish one behind their back.
        if (current.CarriesTheEnvelope)
        {
            throw new DomainConflictException(
                "A definition of a custom workflow is published through its own route, " +
                "and not through the route of the versions of the engine.");
        }

        // The payload is a workflow of the engine: a definition that the engine cannot
        // read is refused here, and not when an instance of it is started.
        await DefinitionPayload.RefuseIfUnreadableAsync(
            payloadValidator,
            request.DefinitionPayload,
            cancellationToken);

        // The version that is replaced is deprecated and not deleted: the instances that
        // run it still point at it.
        current.Deprecate();

        var next = WorkflowDefinition.Create(
            current.Key,
            current.Version + 1,
            string.IsNullOrWhiteSpace(request.Name) ? current.Name : request.Name,
            string.IsNullOrWhiteSpace(request.Description) ? current.Description : request.Description,
            request.DefinitionPayload,
            current.TenantId,
            clock.UtcNow,
            request.ServiceLevelMinutes is { } minutes
                ? TimeSpan.FromMinutes(minutes)
                : current.ServiceLevel);

        await repository.SaveDefinitionAsync(current, cancellationToken);
        await repository.SaveDefinitionAsync(next, cancellationToken);

        return new UpdateWorkflowDefinitionResponse(
            WorkflowDefinitionViews.Of(next));
    }
}
