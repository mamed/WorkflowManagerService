using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.GraphSpecs;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.GraphSpecs;

/// <summary>
/// Changes a GraphSpec template of the AI (D6).
/// </summary>
/// <remarks>
/// The change creates the next version of the template and sends it to the review again:
/// a template that is already approved is immutable, and a change is a new version.
/// <para>
/// The **precondition is optional**: a caller that holds no hash writes the template it
/// holds, and a caller that holds a stale hash is refused with a conflict of the
/// precondition.
/// </para>
/// </remarks>
public sealed record ChangeGraphSpecTemplateRequest
    : CallerWriteRequestBase, IRequest<ChangeGraphSpecTemplateResponse>, IAuthorizableRequest
{
    /// <summary>The template that is changed.</summary>
    public Guid TemplateId { get; init; }

    /// <summary>The name of the template, when the body carries it.</summary>
    public string? Name { get; init; }

    /// <summary>The definition of the template, when the body carries it.</summary>
    public string? Definition { get; init; }

    /// <summary>
    /// The hash of the content the caller read, when the caller carries one.
    /// </summary>
    public string? ExpectedContentSha256 { get; init; }

    public string Action => "graph_spec_template.changed";

    public string ResourceType => "GraphSpecTemplate";

    public string ResourceId => TemplateId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowGraphSpecWrite.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (Name is null && Definition is null)
        {
            yield return new ValidationFailure(
                nameof(Definition),
                "A change that changes nothing is not a change.");
        }

        if (Name is { } name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                yield return new ValidationFailure(nameof(Name), "A template needs a name.");
            }
            else if (name.Trim().Length > GraphSpecPolicy.NameMaxLength)
            {
                yield return new ValidationFailure(
                    nameof(Name),
                    $"The name of a template is at most {GraphSpecPolicy.NameMaxLength} characters long.");
            }
            else if (!GraphSpecCatalogue.Holds(name))
            {
                yield return new ValidationFailure(
                    nameof(Name),
                    "The name of a template is the name of a graph of the catalogue of the AI.");
            }
        }

        if (Definition is { } definition && string.IsNullOrWhiteSpace(definition))
        {
            yield return new ValidationFailure(nameof(Definition), "A template needs a definition.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> AuditDetails()
    {
        var changed = new List<string>();

        if (Name is not null)
        {
            changed.Add("name");
        }

        if (Definition is not null)
        {
            changed.Add("definition");
        }

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["template_id"] = TemplateId.ToString(),
            ["changed_fields"] = string.Join(",", changed),
        };
    }
}

/// <summary>The template after the change.</summary>
public sealed record ChangeGraphSpecTemplateResponse(GraphSpecTemplateView Template);

/// <summary>
/// Changes a GraphSpec template of the AI (D6).
/// </summary>
public sealed class ChangeGraphSpecTemplateHandler(
    IGraphSpecTemplateRepository repository,
    IClock clock)
    : IRequestHandler<ChangeGraphSpecTemplateRequest, ChangeGraphSpecTemplateResponse>
{
    public async Task<ChangeGraphSpecTemplateResponse> HandleAsync(
        ChangeGraphSpecTemplateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var template = await repository.FindAsync(request.TemplateId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"The template {request.TemplateId} does not exist.");

        template.EnsureContentIs(request.ExpectedContentSha256);

        template.Change(request.Name, request.Definition, request.UserId, clock.UtcNow);

        await repository.SaveAsync(template, cancellationToken);

        return new ChangeGraphSpecTemplateResponse(GraphSpecTemplateViews.Of(template));
    }
}
