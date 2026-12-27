using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.DocumentTemplates;

/// <summary>
/// Creates a template of a document (D17).
/// </summary>
/// <remarks>
/// The template is created with a draft: it waits for its first version, and a version
/// waits for the approval of somebody else.
/// </remarks>
public sealed record CreateDocumentTemplateRequest
    : CallerWriteRequestBase, IRequest<CreateDocumentTemplateResponse>, IAuthorizableRequest
{
    /// <summary>The code of the template.</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>The name of the template in Arabic.</summary>
    public string NameAr { get; init; } = string.Empty;

    /// <summary>The name of the template in English.</summary>
    public string NameEn { get; init; } = string.Empty;

    /// <summary>The kind of the file the template carries.</summary>
    public DocumentTemplateKind Kind { get; init; }

    /// <summary>The level of sensitivity of the template (§4.5).</summary>
    public CorrespondenceClassification Classification { get; init; }

    public string Action => "document_template.created";

    public string ResourceType => "DocumentTemplate";

    /// <summary>The template is not there yet, so the tenant is the resource of it.</summary>
    public string ResourceId => TenantId;

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateWrite.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (string.IsNullOrWhiteSpace(Code))
        {
            yield return new ValidationFailure(nameof(Code), "A template needs a code.");
        }
        else if (Code.Trim().Length > DocumentTemplatePolicy.CodeMaxLength)
        {
            yield return new ValidationFailure(
                nameof(Code),
                $"The code of a template is at most {DocumentTemplatePolicy.CodeMaxLength} characters long.");
        }

        if (string.IsNullOrWhiteSpace(NameAr))
        {
            yield return new ValidationFailure(nameof(NameAr), "A template needs a name in Arabic.");
        }
        else if (NameAr.Trim().Length > DocumentTemplatePolicy.NameMaxLength)
        {
            yield return new ValidationFailure(
                nameof(NameAr),
                $"The name of a template is at most {DocumentTemplatePolicy.NameMaxLength} characters long.");
        }

        if (string.IsNullOrWhiteSpace(NameEn))
        {
            yield return new ValidationFailure(nameof(NameEn), "A template needs a name in English.");
        }
        else if (NameEn.Trim().Length > DocumentTemplatePolicy.NameMaxLength)
        {
            yield return new ValidationFailure(
                nameof(NameEn),
                $"The name of a template is at most {DocumentTemplatePolicy.NameMaxLength} characters long.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["code"] = Code.Trim(),
            ["kind"] = Kind.ToWire(),
            ["classification"] = Classification.ToWire(),
        };
}

/// <summary>The template that was created.</summary>
public sealed record CreateDocumentTemplateResponse(DocumentTemplateView Template);

/// <summary>
/// Creates a template of a document (D17).
/// </summary>
public sealed class CreateDocumentTemplateHandler(
    IDocumentTemplateRepository repository,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<CreateDocumentTemplateRequest, CreateDocumentTemplateResponse>
{
    public async Task<CreateDocumentTemplateResponse> HandleAsync(
        CreateDocumentTemplateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The studio shows the templates of the levels the caller may see, and a
        // template of another level would be one the caller may neither read nor list
        // (§4.5). The create asks the same chain the list asks.
        var levels = await DocumentTemplateClearance.LevelsVisibleToAsync(
            aclEvaluator,
            request.UserId,
            request.TenantId,
            cancellationToken);

        if (!levels.Contains(request.Classification))
        {
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowDocumentTemplateReadRestricted.Value,
                "DocumentTemplate",
                request.TenantId);
        }

        var template = DocumentTemplate.Create(
            request.TenantId,
            request.Code,
            request.NameAr,
            request.NameEn,
            request.Kind,
            request.Classification,
            request.UserId,
            clock.UtcNow);

        await repository.AddAsync(template, cancellationToken);

        return new CreateDocumentTemplateResponse(DocumentTemplateViews.Of(template));
    }
}
