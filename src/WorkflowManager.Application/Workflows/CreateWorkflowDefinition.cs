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

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Definition.Create";

    public string ResourceType => "WorkflowDefinition";

    public string ResourceId => Key;

    public string RequiredPermission => PermissionKey.WorkflowDefinitionWrite.Value;

    public ResourceScope Scope => ResourceScope.WorkflowDefinition;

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
    }
}

public sealed record CreateWorkflowDefinitionResponse(Guid DefinitionId, int Version);

public sealed class CreateWorkflowDefinitionHandler(
    IWorkflowRepository repository,
    IClock clock)
    : IRequestHandler<CreateWorkflowDefinitionRequest, CreateWorkflowDefinitionResponse>
{
    public async Task<CreateWorkflowDefinitionResponse> HandleAsync(
        CreateWorkflowDefinitionRequest request,
        CancellationToken cancellationToken)
    {
        var definition = WorkflowDefinition.Create(
            request.Key,
            version: 1,
            request.Name,
            request.Description,
            request.DefinitionPayload,
            request.TenantId,
            clock.UtcNow);

        await repository.SaveDefinitionAsync(definition, cancellationToken);

        return new CreateWorkflowDefinitionResponse(definition.Id, definition.Version);
    }
}
