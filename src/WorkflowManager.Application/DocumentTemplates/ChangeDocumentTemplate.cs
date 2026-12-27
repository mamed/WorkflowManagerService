using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.DocumentTemplates;

/// <summary>
/// Changes a template of the studio: its names and its state (D17).
/// </summary>
/// <remarks>
/// The change names the fields it changes: a field that is not in the body is a field
/// that is not written (D41). The **level** of the template is not one of them: the
/// level never goes down (§4.5), and a template that was created as <c>Secret</c> stays
/// <c>Secret</c>.
/// <para>
/// The change carries a **precondition**: the hash of the content of the template that
/// the caller read. A caller that sends a hash that does not match is refused, so two
/// officers that read the same template do not overwrite each other.
/// </para>
/// </remarks>
public sealed record ChangeDocumentTemplateRequest
    : CallerWriteRequestBase, IRequest<ChangeDocumentTemplateResponse>, IAuthorizableRequest
{
    /// <summary>The template that is changed.</summary>
    public Guid TemplateId { get; init; }

    /// <summary>The name of the template in Arabic, when it changes.</summary>
    public string? NameAr { get; init; }

    /// <summary>The name of the template in English, when it changes.</summary>
    public string? NameEn { get; init; }

    /// <summary>The state of the template, when it changes.</summary>
    public DocumentTemplateStatus? Status { get; init; }

    /// <summary>The hash of the content the caller read, when the caller sends one.</summary>
    public string? ExpectedContentSha256 { get; init; }

    public string Action => "document_template.changed";

    public string ResourceType => "DocumentTemplate";

    public string ResourceId => TemplateId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateWrite.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (NameAr is { } nameAr && nameAr.Trim().Length > DocumentTemplatePolicy.NameMaxLength)
        {
            yield return new ValidationFailure(
                nameof(NameAr),
                $"The name of a template is at most {DocumentTemplatePolicy.NameMaxLength} characters long.");
        }

        if (NameEn is { } nameEn && nameEn.Trim().Length > DocumentTemplatePolicy.NameMaxLength)
        {
            yield return new ValidationFailure(
                nameof(NameEn),
                $"The name of a template is at most {DocumentTemplatePolicy.NameMaxLength} characters long.");
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The record says **which fields** changed and not what they carry: the names of a
    /// template are the text of the caller, and the trail of the tenant does not carry
    /// the text of the caller (Annex E). The state is a word of the vocabulary of the
    /// platform, so it is carried.
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails()
    {
        var changed = new List<string>();

        if (NameAr is not null)
        {
            changed.Add("name_ar");
        }

        if (NameEn is not null)
        {
            changed.Add("name_en");
        }

        if (Status is not null)
        {
            changed.Add("status");
        }

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["template_id"] = TemplateId.ToString(),
            ["changed_fields"] = string.Join(',', changed),
            ["status"] = Status?.ToWire() ?? string.Empty,
        };
    }
}

/// <summary>The template after the change.</summary>
public sealed record ChangeDocumentTemplateResponse(DocumentTemplateView Template);

/// <summary>
/// Changes a template of the studio: its names and its state (D17).
/// </summary>
public sealed class ChangeDocumentTemplateHandler(
    IDocumentTemplateRepository repository,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<ChangeDocumentTemplateRequest, ChangeDocumentTemplateResponse>
{
    public async Task<ChangeDocumentTemplateResponse> HandleAsync(
        ChangeDocumentTemplateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var template = await repository.FindAsync(request.TemplateId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"The template {request.TemplateId} does not exist.");

        await DocumentTemplateClearance.EnsureVisibleAsync(
            aclEvaluator,
            template.Classification,
            request.UserId,
            request.TenantId,
            request.TemplateId.ToString(),
            cancellationToken);

        // The precondition of the change: the caller read the template, and the template
        // has not moved since.
        template.EnsureContentIs(request.ExpectedContentSha256);

        var now = clock.UtcNow;

        template.Change(request.NameAr, request.NameEn, request.Status, now);

        await repository.SaveAsync(template, cancellationToken);

        return new ChangeDocumentTemplateResponse(DocumentTemplateViews.Of(template));
    }
}
