using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.DocumentTemplates;

/// <summary>
/// Writes a version of a template of a document (D17).
/// </summary>
/// <remarks>
/// The versions are append-only: a version that is approved is immutable, and a change
/// creates the next version. The version carries the key of the object that holds the
/// bytes of the file and the hash of its content — the bytes themselves live in the
/// store of the objects and not in a row of the database.
/// <para>
/// The version **inherits the level of its template** (D17): a version of a template
/// that is <c>Secret</c> is <c>Secret</c>, and a version never lowers the level of the
/// template it belongs to.
/// </para>
/// </remarks>
public sealed record CreateDocumentTemplateVersionRequest
    : CallerWriteRequestBase, IRequest<CreateDocumentTemplateVersionResponse>, IAuthorizableRequest
{
    /// <summary>The template the version belongs to.</summary>
    public Guid TemplateId { get; init; }

    /// <summary>The key of the object that carries the bytes of the file of the version.</summary>
    public string StorageKey { get; init; } = string.Empty;

    /// <summary>The hash of the bytes of the file of the version.</summary>
    public string ContentSha256 { get; init; } = string.Empty;

    /// <summary>The names of the placeholders the file of the version carries.</summary>
    public IReadOnlyList<string> Placeholders { get; init; } = [];

    public string Action => "document_template.version.created";

    public string ResourceType => "DocumentTemplate";

    /// <summary>The resource of the request is the template the version belongs to.</summary>
    public string ResourceId => TemplateId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateWrite.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (string.IsNullOrWhiteSpace(StorageKey))
        {
            yield return new ValidationFailure(nameof(StorageKey), "A version needs the key of the object of its file.");
        }
        else if (StorageKey.Trim().Length > DocumentTemplatePolicy.StorageKeyMaxLength)
        {
            yield return new ValidationFailure(
                nameof(StorageKey),
                $"The key of the object of a version is at most {DocumentTemplatePolicy.StorageKeyMaxLength} characters long.");
        }

        if (string.IsNullOrWhiteSpace(ContentSha256))
        {
            yield return new ValidationFailure(nameof(ContentSha256), "A version needs the hash of the content of its file.");
        }
        else if (ContentSha256.Trim().Length > DocumentTemplatePolicy.Sha256MaxLength)
        {
            yield return new ValidationFailure(
                nameof(ContentSha256),
                $"The hash of the content of a version is at most {DocumentTemplatePolicy.Sha256MaxLength} characters long.");
        }

        if (Placeholders.Count > DocumentTemplatePolicy.MaxPlaceholders)
        {
            yield return new ValidationFailure(
                nameof(Placeholders),
                $"A version carries at most {DocumentTemplatePolicy.MaxPlaceholders} placeholders.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["template_id"] = TemplateId.ToString(),
            ["placeholder_count"] = Placeholders.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
}

/// <summary>The version that was written, with the template that waits for its approval.</summary>
/// <param name="Version">The version that was written.</param>
/// <param name="Template">
/// The template the version belongs to: the write moved its content, so the answer
/// carries the new hash of the record.
/// </param>
public sealed record CreateDocumentTemplateVersionResponse(
    DocumentTemplateVersionView Version,
    DocumentTemplateView Template);

/// <summary>
/// Writes a version of a template of a document (D17).
/// </summary>
public sealed class CreateDocumentTemplateVersionHandler(
    IDocumentTemplateRepository repository,
    IDocumentTemplateVersionRepository versions,
    IAclEvaluator aclEvaluator,
    IUnitOfWork unitOfWork,
    IClock clock)
    : IRequestHandler<CreateDocumentTemplateVersionRequest, CreateDocumentTemplateVersionResponse>
{
    public async Task<CreateDocumentTemplateVersionResponse> HandleAsync(
        CreateDocumentTemplateVersionRequest request,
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

        var now = clock.UtcNow;

        // The template waits for the approval of the version that was just written: a
        // retired template is refused here, because it gets no new version.
        template.SubmitVersion(now);

        // The number of the version is taken under the lock of the row of the template,
        // and the lock is held until the transaction of the request ends. The write is
        // flushed first, so that the transaction is open when the lock is taken.
        await unitOfWork.FlushAsync(cancellationToken);

        var number = await versions.NextVersionNumberAsync(
            request.TemplateId,
            request.TenantId,
            cancellationToken);

        DocumentTemplateVersion version;

        try
        {
            version = DocumentTemplateVersion.Create(
                request.TenantId,
                request.TemplateId,
                number,
                request.StorageKey,
                request.ContentSha256,
                request.Placeholders,
                template.Classification,
                request.UserId,
                now);
        }
        catch (ArgumentException mismatch)
        {
            // The key of the clean object lies under the wrong prefix: the object would
            // be found by a caller who may not see the template it belongs to (§4.5).
            throw new ValidationException(
            [
                new ValidationFailure(nameof(request.StorageKey), mismatch.Message),
            ]);
        }

        await versions.AddAsync(version, cancellationToken);
        await repository.SaveAsync(template, cancellationToken);

        return new CreateDocumentTemplateVersionResponse(
            DocumentTemplateViews.Of(version),
            DocumentTemplateViews.Of(template));
    }
}

/// <summary>
/// Approves a version of a template of a document (D17).
/// </summary>
/// <remarks>
/// The four eyes of the approval are unconditional: the author of a version may not
/// approve it, and the approval is a permission of its own, so that the two eyes may
/// be two different officers.
/// </remarks>
public sealed record ApproveDocumentTemplateVersionRequest
    : CallerWriteRequestBase, IRequest<ApproveDocumentTemplateVersionResponse>, IAuthorizableRequest
{
    /// <summary>The version that is approved.</summary>
    public Guid VersionId { get; init; }

    /// <summary>The template the version belongs to.</summary>
    public Guid TemplateId { get; init; }

    /// <summary>The version of the record of the template the caller read, when the caller sends one.</summary>
    public string? ExpectedContentSha256 { get; init; }

    public string Action => "document_template.version.approved";

    public string ResourceType => "DocumentTemplate";

    /// <summary>The resource of the request is the template the version belongs to.</summary>
    public string ResourceId => TemplateId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateApprove.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["version_id"] = VersionId.ToString(),
        };
}

/// <summary>The version that was approved, with the template that names it.</summary>
public sealed record ApproveDocumentTemplateVersionResponse(
    DocumentTemplateVersionView Version,
    DocumentTemplateView Template);

/// <summary>
/// Approves a version of a template of a document (D17).
/// </summary>
public sealed class ApproveDocumentTemplateVersionHandler(
    IDocumentTemplateRepository repository,
    IDocumentTemplateVersionRepository versions,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<ApproveDocumentTemplateVersionRequest, ApproveDocumentTemplateVersionResponse>
{
    public async Task<ApproveDocumentTemplateVersionResponse> HandleAsync(
        ApproveDocumentTemplateVersionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var version = await versions.FindAsync(request.VersionId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"The version {request.VersionId} does not exist.");

        if (version.TemplateId != request.TemplateId)
        {
            throw new TemplateVersionMismatchException(
                "The version does not belong to the template of the request.");
        }

        var template = await repository.FindAsync(request.TemplateId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"The template {request.TemplateId} does not exist.");

        await DocumentTemplateClearance.EnsureVisibleAsync(
            aclEvaluator,
            template.Classification,
            request.UserId,
            request.TenantId,
            request.TemplateId.ToString(),
            cancellationToken);

        // The precondition: the caller read the template, and the template has not moved
        // since. The version of the record of the template is the one the caller holds:
        // the contract of the web client carries no version of a version, and the one
        // that travels in the If-Match is the one of the template.
        template.EnsureContentIs(request.ExpectedContentSha256);

        var now = clock.UtcNow;

        version.Approve(request.UserId, now);

        // The template names the version that may be rendered: the approval of a
        // version is what makes a template renderable.
        template.ActivateVersion(version.Id, now);

        await versions.SaveAsync(version, cancellationToken);
        await repository.SaveAsync(template, cancellationToken);

        return new ApproveDocumentTemplateVersionResponse(
            DocumentTemplateViews.Of(version),
            DocumentTemplateViews.Of(template));
    }
}

/// <summary>
/// Refuses a version of a template of a document (D17).
/// </summary>
/// <remarks>
/// The refusal is the other half of the approval: it has the same two eyes, and the
/// reason of the refusal stays with the version and not in the trail of the tenant
/// (Annex E).
/// </remarks>
public sealed record RefuseDocumentTemplateVersionRequest
    : CallerWriteRequestBase, IRequest<RefuseDocumentTemplateVersionResponse>, IAuthorizableRequest
{
    /// <summary>The version that is refused.</summary>
    public Guid VersionId { get; init; }

    /// <summary>The template the version belongs to.</summary>
    public Guid TemplateId { get; init; }

    /// <summary>The reason of the refusal.</summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>The version of the record of the template the caller read, when the caller sends one.</summary>
    public string? ExpectedContentSha256 { get; init; }

    public string Action => "document_template.version.refused";

    public string ResourceType => "DocumentTemplate";

    /// <summary>The resource of the request is the template the version belongs to.</summary>
    public string ResourceId => TemplateId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateApprove.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (string.IsNullOrWhiteSpace(Reason))
        {
            yield return new ValidationFailure(nameof(Reason), "A refusal needs a reason.");
        }
        else if (Reason.Trim().Length > DocumentTemplatePolicy.RefusalReasonMaxLength)
        {
            // The reason of a refusal stays with the version, and the row that carries it
            // is bounded: a reason that does not fit is refused here and not by the
            // database.
            yield return new ValidationFailure(
                nameof(Reason),
                $"The reason of a refusal is at most {DocumentTemplatePolicy.RefusalReasonMaxLength} characters long.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["version_id"] = VersionId.ToString(),
        };
}

/// <summary>The version that was refused, with the template that waited for it.</summary>
public sealed record RefuseDocumentTemplateVersionResponse(
    DocumentTemplateVersionView Version,
    DocumentTemplateView Template);

/// <summary>
/// Refuses a version of a template of a document (D17).
/// </summary>
public sealed class RefuseDocumentTemplateVersionHandler(
    IDocumentTemplateVersionRepository versions,
    IDocumentTemplateRepository repository,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<RefuseDocumentTemplateVersionRequest, RefuseDocumentTemplateVersionResponse>
{
    public async Task<RefuseDocumentTemplateVersionResponse> HandleAsync(
        RefuseDocumentTemplateVersionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var version = await versions.FindAsync(request.VersionId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"The version {request.VersionId} does not exist.");

        if (version.TemplateId != request.TemplateId)
        {
            throw new TemplateVersionMismatchException(
                "The version does not belong to the template of the request.");
        }

        var template = await repository.FindAsync(request.TemplateId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"The template {request.TemplateId} does not exist.");

        await DocumentTemplateClearance.EnsureVisibleAsync(
            aclEvaluator,
            template.Classification,
            request.UserId,
            request.TenantId,
            request.TemplateId.ToString(),
            cancellationToken);

        // The precondition: the caller read the template, and the template has not moved
        // since.
        template.EnsureContentIs(request.ExpectedContentSha256);

        // The clock of the request is read once: the version and the template carry the
        // same moment, and a clock that moves between the two writes two moments.
        var now = clock.UtcNow;

        version.Refuse(request.UserId, request.Reason, now);

        // The template keeps the version it may render, and it waits for another
        // version when it has none.
        template.RefuseVersion(now);

        await versions.SaveAsync(version, cancellationToken);
        await repository.SaveAsync(template, cancellationToken);

        return new RefuseDocumentTemplateVersionResponse(
            DocumentTemplateViews.Of(version),
            DocumentTemplateViews.Of(template));
    }
}

/// <summary>
/// Reads a page of the versions of a template of a document.
/// </summary>
/// <remarks>
/// The versions of a template are append-only: a version that is approved is immutable,
/// and the page is read from the oldest to the newest.
/// </remarks>
public sealed record ListDocumentTemplateVersionsRequest
    : CallerRequestBase, IRequest<ListDocumentTemplateVersionsResponse>, IAuthorizableRequest
{
    /// <summary>The template whose versions are read.</summary>
    public Guid TemplateId { get; init; }

    /// <summary>The number of the page that is asked for.</summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    /// <summary>The size of the page that is asked for.</summary>
    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "document_template.versions.listed";

    public string ResourceType => "DocumentTemplate";

    public string ResourceId => TemplateId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn() =>
        [];
}

/// <summary>A page of the versions of a template.</summary>
public sealed record ListDocumentTemplateVersionsResponse(
    IReadOnlyList<DocumentTemplateVersionView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads a page of the versions of a template of a document.
/// </summary>
public sealed class ListDocumentTemplateVersionsHandler(
    IDocumentTemplateRepository repository,
    IDocumentTemplateVersionRepository versions,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ListDocumentTemplateVersionsRequest, ListDocumentTemplateVersionsResponse>
{
    public async Task<ListDocumentTemplateVersionsResponse> HandleAsync(
        ListDocumentTemplateVersionsRequest request,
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

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var result = await versions.PageForTemplateAsync(
            request.TemplateId,
            request.TenantId,
            page,
            cancellationToken);

        return new ListDocumentTemplateVersionsResponse(
            [.. result.Items.Select(version => DocumentTemplateViews.Of(version))],
            page.PageNumber,
            page.PageSize,
            result.Total);
    }
}
