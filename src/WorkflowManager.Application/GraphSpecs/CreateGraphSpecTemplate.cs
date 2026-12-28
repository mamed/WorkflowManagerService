using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.GraphSpecs;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.GraphSpecs;

/// <summary>
/// Drafts a GraphSpec template of the AI (D6).
/// </summary>
/// <remarks>
/// The drafted template goes to the review at once: a template is used only after the
/// four eyes of the approval have been through it.
/// </remarks>
public sealed record CreateGraphSpecTemplateRequest
    : CallerWriteRequestBase, IRequest<CreateGraphSpecTemplateResponse>, IAuthorizableRequest
{
    /// <summary>The name of the template: it is the name of a graph of the catalogue.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The definition of the template, in the language of the GraphSpec.</summary>
    public string Definition { get; init; } = string.Empty;

    public string Action => "graph_spec_template.created";

    public string ResourceType => "GraphSpecTemplate";

    /// <summary>The template is not there yet, so the tenant is the resource of it.</summary>
    public string ResourceId => TenantId;

    public string RequiredPermission => PermissionKey.WorkflowGraphSpecWrite.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            yield return new ValidationFailure(nameof(Name), "A template needs a name.");
        }
        else if (Name.Trim().Length > GraphSpecPolicy.NameMaxLength)
        {
            yield return new ValidationFailure(
                nameof(Name),
                $"The name of a template is at most {GraphSpecPolicy.NameMaxLength} characters long.");
        }
        else if (!GraphSpecCatalogue.Holds(Name))
        {
            yield return new ValidationFailure(
                nameof(Name),
                "The name of a template is the name of a graph of the catalogue of the AI.");
        }

        if (string.IsNullOrWhiteSpace(Definition))
        {
            yield return new ValidationFailure(nameof(Definition), "A template needs a definition.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["name"] = Name.Trim(),
        };
}

/// <summary>The template that was drafted.</summary>
public sealed record CreateGraphSpecTemplateResponse(GraphSpecTemplateView Template);

/// <summary>
/// Drafts a GraphSpec template of the AI (D6).
/// </summary>
public sealed class CreateGraphSpecTemplateHandler(
    IGraphSpecTemplateRepository repository,
    IClock clock)
    : IRequestHandler<CreateGraphSpecTemplateRequest, CreateGraphSpecTemplateResponse>
{
    public async Task<CreateGraphSpecTemplateResponse> HandleAsync(
        CreateGraphSpecTemplateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var template = GraphSpecTemplate.Create(
            request.TenantId,
            request.Name,
            request.Definition,
            request.UserId,
            clock.UtcNow);

        await repository.AddAsync(template, cancellationToken);

        return new CreateGraphSpecTemplateResponse(GraphSpecTemplateViews.Of(template));
    }
}
