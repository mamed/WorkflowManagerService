using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.DocumentTemplates;

/// <summary>
/// Writes the record of a document that was rendered (D36, A-18).
/// </summary>
/// <remarks>
/// The rendering happens on the server of the backend-for-frontend (D17): the platform
/// writes no byte of the document. The **record** of the rendering is the platform's, and
/// it says what was rendered, from which version of which template, and where the bytes
/// of it lie.
/// <para>
/// The record **inherits the level of its template** (§4.5): the clean object of a
/// rendered document lies under the prefix of the level of the template it was rendered
/// from, and the record of a level the caller may not see is not in the trail of the
/// tenant.
/// </para>
/// </remarks>
public sealed record RecordRenderedDocumentRequest
    : CallerWriteRequestBase, IRequest<RecordRenderedDocumentResponse>, IAuthorizableRequest
{
    /// <summary>The id of the document that was rendered.</summary>
    public string DocumentId { get; init; } = string.Empty;

    /// <summary>The template the document was rendered from.</summary>
    public Guid TemplateId { get; init; }

    /// <summary>The number of the version of the template the document was rendered from.</summary>
    public int Version { get; init; }

    /// <summary>The hash of the bytes of the rendered document.</summary>
    public string Sha256 { get; init; } = string.Empty;

    /// <summary>The key of the clean object that carries the bytes of the document.</summary>
    public string StorageKey { get; init; } = string.Empty;

    public string Action => "document_template.document.rendered";

    public string ResourceType => "DocumentTemplate";

    /// <summary>The resource of the request is the template the document was rendered from.</summary>
    public string ResourceId => TemplateId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateRender.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (string.IsNullOrWhiteSpace(DocumentId))
        {
            yield return new ValidationFailure(nameof(DocumentId), "A rendered document needs the id of the document.");
        }
        else if (DocumentId.Trim().Length > DocumentTemplatePolicy.DocumentIdMaxLength)
        {
            yield return new ValidationFailure(
                nameof(DocumentId),
                $"The id of a document is at most {DocumentTemplatePolicy.DocumentIdMaxLength} characters long.");
        }

        if (Version < 1)
        {
            yield return new ValidationFailure(nameof(Version), "A version is numbered from one.");
        }

        if (string.IsNullOrWhiteSpace(Sha256))
        {
            yield return new ValidationFailure(nameof(Sha256), "A rendered document needs the hash of its bytes.");
        }
        else if (Sha256.Trim().Length > DocumentTemplatePolicy.Sha256MaxLength)
        {
            yield return new ValidationFailure(
                nameof(Sha256),
                $"The hash of the bytes of a rendered document is at most {DocumentTemplatePolicy.Sha256MaxLength} characters long.");
        }

        if (string.IsNullOrWhiteSpace(StorageKey))
        {
            yield return new ValidationFailure(
                nameof(StorageKey),
                "A rendered document needs the key of the object that carries its bytes.");
        }
        else if (StorageKey.Trim().Length > DocumentTemplatePolicy.StorageKeyMaxLength)
        {
            yield return new ValidationFailure(
                nameof(StorageKey),
                $"The key of the object of a rendered document is at most {DocumentTemplatePolicy.StorageKeyMaxLength} characters long.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["document_id"] = DocumentId.Trim(),
            ["template_id"] = TemplateId.ToString(),
            ["version"] = Version.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
}

/// <summary>The record of the document that was rendered.</summary>
public sealed record RecordRenderedDocumentResponse(RenderedDocumentView Document);

/// <summary>
/// Writes the record of a document that was rendered (D36, A-18).
/// </summary>
public sealed class RecordRenderedDocumentHandler(
    IDocumentTemplateRepository repository,
    IDocumentTemplateVersionRepository versions,
    IRenderedDocumentRepository documents,
    IDocumentRenderLockRepository locks,
    IUnitOfWork unitOfWork,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<RecordRenderedDocumentRequest, RecordRenderedDocumentResponse>
{
    public async Task<RecordRenderedDocumentResponse> HandleAsync(
        RecordRenderedDocumentRequest request,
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

        // Only the active version of an active template may be rendered (D17): the
        // refusal is the code of the group of the templates.
        var version = await versions.FindByNumberAsync(
                request.TemplateId,
                request.Version,
                request.TenantId,
                cancellationToken)
            ?? throw new ResourceNotFoundException("The version of the request does not exist.");

        if (!version.IsActive || template.ActiveVersionId != version.Id || !template.IsRenderable)
        {
            throw new TemplateNotApprovedException(
                "Only the active version of an active template may be rendered.",
                version.Id);
        }

        var now = clock.UtcNow;

        RenderedDocument document;

        try
        {
            document = RenderedDocument.Create(
                request.TenantId,
                request.DocumentId,
                request.TemplateId,
                request.Version,
                request.Sha256,
                request.StorageKey,
                template.Classification,
                request.UserId,
                now);
        }
        catch (ArgumentException mismatch)
        {
            // The key of the clean object lies under the wrong prefix: the object was
            // written where a caller who may not see the template would find it.
            throw new ValidationException(
            [
                new ValidationFailure(nameof(request.StorageKey), mismatch.Message),
            ]);
        }

        // The lock of the document: two officers do not render the same document at the
        // same moment (A-18). The claim is made inside the transaction of the request,
        // so a rendering that is refused leaves no lock behind, and the claim is one
        // statement — two officers never both believe that they hold the lock.
        await unitOfWork.FlushAsync(cancellationToken);

        var claim = new DocumentRenderLockClaim(
            request.TenantId,
            document.DocumentId,
            request.UserId,
            now,
            now.AddMinutes(DocumentTemplatePolicy.DocumentLockMinutes));

        var held = await locks.TryClaimAsync(claim, cancellationToken);

        if (held is null)
        {
            var current = await locks.FindAsync(request.TenantId, document.DocumentId, cancellationToken);

            throw new TemplateLockConflictException(
                "The document is held by another officer, and it may not be rendered at the same moment.",
                current?.HolderUserId ?? string.Empty,
                current?.ExpiresAtUtc);
        }

        await documents.AddAsync(document, cancellationToken);

        return new RecordRenderedDocumentResponse(DocumentTemplateViews.Of(document));
    }
}
