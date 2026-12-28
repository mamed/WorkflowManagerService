using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.GraphSpecs;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.GraphSpecs;

/// <summary>
/// Decides of a version of a GraphSpec template of the AI: the four eyes (D6).
/// </summary>
/// <remarks>
/// The approver of a version may not be its author, and the rule is unconditional: no
/// role of the tenant walks around it.
/// </remarks>
public sealed record DecideGraphSpecTemplateRequest
    : CallerWriteRequestBase, IRequest<DecideGraphSpecTemplateResponse>, IAuthorizableRequest
{
    /// <summary>The template that is decided.</summary>
    public Guid TemplateId { get; init; }

    /// <summary>Whether the version is approved or refused.</summary>
    public bool Approved { get; init; }

    /// <summary>The reason of a refusal, when the version is refused.</summary>
    public string? Reason { get; init; }

    /// <summary>
    /// The hash of the content the caller read, when the caller carries one.
    /// </summary>
    public string? ExpectedContentSha256 { get; init; }

    public string Action => Approved ? "graph_spec_template.approved" : "graph_spec_template.refused";

    public string ResourceType => "GraphSpecTemplate";

    public string ResourceId => TemplateId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowGraphSpecApprove.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (!Approved && string.IsNullOrWhiteSpace(Reason))
        {
            yield return new ValidationFailure(
                nameof(Reason),
                "A refusal carries the reason: it is the one thing the author has to read.");
        }
        else if (Reason is { } reason && reason.Trim().Length > GraphSpecPolicy.RefusalReasonMaxLength)
        {
            yield return new ValidationFailure(
                nameof(Reason),
                $"The reason of a refusal is at most {GraphSpecPolicy.RefusalReasonMaxLength} characters long.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["template_id"] = TemplateId.ToString(),
            ["decision"] = Approved ? "approved" : "refused",
        };
}

/// <summary>The template after the decision.</summary>
public sealed record DecideGraphSpecTemplateResponse(GraphSpecTemplateView Template);

/// <summary>
/// Decides of a version of a GraphSpec template of the AI: the four eyes (D6).
/// </summary>
public sealed class DecideGraphSpecTemplateHandler(
    IGraphSpecTemplateRepository repository,
    IClock clock)
    : IRequestHandler<DecideGraphSpecTemplateRequest, DecideGraphSpecTemplateResponse>
{
    public async Task<DecideGraphSpecTemplateResponse> HandleAsync(
        DecideGraphSpecTemplateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var template = await repository.FindAsync(request.TemplateId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"The template {request.TemplateId} does not exist.");

        template.EnsureContentIs(request.ExpectedContentSha256);

        if (request.Approved)
        {
            template.Approve(request.UserId, clock.UtcNow);
        }
        else
        {
            template.Refuse(request.UserId, request.Reason ?? string.Empty, clock.UtcNow);
        }

        await repository.SaveAsync(template, cancellationToken);

        return new DecideGraphSpecTemplateResponse(GraphSpecTemplateViews.Of(template));
    }
}
