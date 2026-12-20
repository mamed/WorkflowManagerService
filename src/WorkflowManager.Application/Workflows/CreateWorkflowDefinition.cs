using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Registers a new workflow template. The first version of a key is version 1.
/// </summary>
public sealed record CreateWorkflowDefinitionRequest
    : IRequest<CreateWorkflowDefinitionResponse>, IValidatableRequest, IAuthorizableRequest, IAuditableRequest
{
    public string Key { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string DefinitionPayload { get; init; } = string.Empty;

    /// <summary>
    /// The service level of the workflow, in minutes. Without it the instances of the
    /// definition have no due date and are never late.
    /// </summary>
    public int? ServiceLevelMinutes { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Definition.Create";

    public string ResourceType => "WorkflowDefinition";

    public string ResourceId => Key;

    public string RequiredPermission => PermissionKey.WorkflowDefinitionWrite.Value;

    public ResourceScope Scope => ResourceScope.WorkflowDefinition;

    /// <summary>
    /// The record says what was published: the key, the name and the size of the payload.
    /// The payload itself is the source of the workflow and does not belong in the record.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["key"] = Key,
            ["name"] = Name,
            ["payloadLength"] = DefinitionPayload.Length.ToString(CultureInfo.InvariantCulture),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(Key))
        {
            yield return new ValidationFailure(nameof(Key), "A definition key is required.");
        }

        if (string.IsNullOrWhiteSpace(Name))
        {
            yield return new ValidationFailure(nameof(Name), "A definition name is required.");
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
public sealed record CreateWorkflowDefinitionResponse(WorkflowDefinitionView Definition);

public sealed class CreateWorkflowDefinitionHandler(
    IWorkflowRepository repository,
    IWorkflowPayloadValidator payloadValidator,
    IClock clock)
    : IRequestHandler<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>
{
    public async Task<CreateWorkflowDefinitionResponse> HandleAsync(
        CreateWorkflowDefinitionRequest request,
        CancellationToken cancellationToken)
    {
        // The key belongs to the tenant: a key that is already published is a conflict,
        // and not a second version of the same definition. The version of a definition
        // is published by the update, which reads the definition that is there.
        var existing = await repository.GetLatestDefinitionByKeyAsync(
            request.Key,
            request.TenantId,
            cancellationToken);

        if (existing is not null)
        {
            throw new DomainConflictException(
                $"A workflow definition with key '{request.Key}' already exists for tenant '{request.TenantId}'.");
        }

        // The payload is a workflow of the engine: a definition that the engine cannot
        // read is refused here, and not when an instance of it is started.
        await DefinitionPayload.RefuseIfUnreadableAsync(
            payloadValidator,
            request.DefinitionPayload,
            cancellationToken);

        var definition = WorkflowDefinition.Create(
            request.Key,
            version: 1,
            request.Name,
            request.Description,
            request.DefinitionPayload,
            request.TenantId,
            clock.UtcNow,
            request.ServiceLevelMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : null);

        await repository.SaveDefinitionAsync(definition, cancellationToken);

        return new CreateWorkflowDefinitionResponse(
            new WorkflowDefinitionView(
                definition.Id,
                definition.Key,
                definition.Version,
                definition.Name,
                definition.Description,
                definition.IsActive,
                definition.ServiceLevel is { } serviceLevel ? (int)serviceLevel.TotalMinutes : null,
                definition.TenantId,
                definition.CreatedAtUtc));
    }
}
