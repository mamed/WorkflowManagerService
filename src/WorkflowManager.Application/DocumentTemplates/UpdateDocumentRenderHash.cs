using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.DocumentTemplates;

/// <summary>
/// Writes the hash of the rendering of a document (A-20).
/// </summary>
/// <remarks>
/// The backend-for-frontend renders the document in-process (D17) and reports the hash of
/// the bytes it rendered. The platform writes no byte of the document: it writes the
/// **record** of the rendering (D36), and the record carries the hash.
/// <para>
/// The caller is the service principal of the backend-for-frontend. When it acts on behalf
/// of a human user it names that user in <c>X-Actor-Id</c>, and the platform validates the
/// actor against the tenant of the token before it records him; a pure system call records
/// <c>system:cms-bff</c>.
/// </para>
/// <para>
/// The record is appended: a report of a rendering is a record of its own, and the newest
/// record of a document is the one that says how the document stands now. The lock of the
/// studio is not taken here - the lock is the concern of the interactive studio, and the
/// report of the backend-for-frontend is not an interactive rendering.
/// </para>
/// </remarks>
public sealed record UpdateDocumentRenderHashRequest
    : CallerWriteRequestBase, IRequest<UpdateDocumentRenderHashResponse>, IAuthorizableRequest
{
    /// <summary>The id of the document whose rendering is written.</summary>
    public string DocumentId { get; init; } = string.Empty;

    /// <summary>The template the document was rendered from.</summary>
    public Guid TemplateId { get; init; }

    /// <summary>The number of the version of the template the document was rendered from.</summary>
    public int Version { get; init; }

    /// <summary>The hash of the bytes of the rendering.</summary>
    public string Sha256 { get; init; } = string.Empty;

    /// <summary>The key of the clean object that carries the bytes of the rendering.</summary>
    public string StorageKey { get; init; } = string.Empty;

    /// <summary>
    /// The user the service principal acts for, as the <c>X-Actor-Id</c> header carries
    /// it. When it is absent the write is a pure system call.
    /// </summary>
    public string? ActorUserId { get; init; }

    public string Action => "document.render_hash.update";

    public string ResourceType => "Document";

    public string ResourceId => DocumentId;

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateRender.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>The actor of a pure system call: the backend-for-frontend itself.</summary>
    public const string SystemActor = "system:cms-bff";

    /// <summary>The longest actor identifier the platform accepts.</summary>
    public const int MaxActorIdLength = 128;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwnOfTheWrite()
    {
        if (string.IsNullOrWhiteSpace(DocumentId))
        {
            yield return new ValidationFailure(
                nameof(DocumentId),
                "A render hash needs the id of the document.");
        }
        else if (DocumentId.Trim().Length > DocumentTemplatePolicy.DocumentIdMaxLength)
        {
            yield return new ValidationFailure(
                nameof(DocumentId),
                $"The id of a document is at most {DocumentTemplatePolicy.DocumentIdMaxLength} characters long.");
        }

        if (TemplateId == Guid.Empty)
        {
            yield return new ValidationFailure(
                nameof(TemplateId),
                "A render hash needs the template the document was rendered from.");
        }

        if (Version < 1)
        {
            yield return new ValidationFailure(nameof(Version), "A version is numbered from one.");
        }

        if (string.IsNullOrWhiteSpace(Sha256))
        {
            yield return new ValidationFailure(
                nameof(Sha256),
                "A render hash needs the hash of the bytes of the rendering.");
        }
        else if (Sha256.Trim().Length > DocumentTemplatePolicy.Sha256MaxLength)
        {
            yield return new ValidationFailure(
                nameof(Sha256),
                $"The hash of the bytes of a rendering is at most {DocumentTemplatePolicy.Sha256MaxLength} characters long.");
        }

        if (string.IsNullOrWhiteSpace(StorageKey))
        {
            yield return new ValidationFailure(
                nameof(StorageKey),
                "A render hash needs the key of the object that carries the bytes of the rendering.");
        }
        else if (StorageKey.Trim().Length > DocumentTemplatePolicy.StorageKeyMaxLength)
        {
            yield return new ValidationFailure(
                nameof(StorageKey),
                $"The key of the object of a rendering is at most {DocumentTemplatePolicy.StorageKeyMaxLength} characters long.");
        }

        if (!string.IsNullOrWhiteSpace(ActorUserId) && ActorUserId.Length > MaxActorIdLength)
        {
            yield return new ValidationFailure(
                nameof(ActorUserId),
                $"An actor identifier is at most {MaxActorIdLength} characters long.");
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

/// <summary>The record of the rendering that was written.</summary>
public sealed record UpdateDocumentRenderHashResponse(DocumentRenderHashView RenderHash);

/// <summary>
/// Writes the hash of the rendering of a document (A-20), and validates the actor it acts
/// for.
/// </summary>
public sealed class UpdateDocumentRenderHashHandler(
    IDocumentTemplateRepository templates,
    IRenderedDocumentRepository documents,
    IDirectoryReader directory,
    IUnitOfWork unitOfWork,
    IClock clock)
    : IRequestHandler<UpdateDocumentRenderHashRequest, UpdateDocumentRenderHashResponse>
{
    public async Task<UpdateDocumentRenderHashResponse> HandleAsync(
        UpdateDocumentRenderHashRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The actor of the record: the user the service principal acts for, when it names
        // one, and the backend-for-frontend itself when the call is a pure system call.
        var actor = await ResolveActorAsync(request, cancellationToken);

        // The level of the rendering is the level of the template it was rendered from
        // (§4.5): the platform does not take the level from the caller, and a downgrade is
        // not a thing that happens here.
        var template = await templates.FindAsync(request.TemplateId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException(
                $"The template '{request.TemplateId}' is not there.");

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
                actor,
                clock.UtcNow);
        }
        catch (ArgumentException mismatch) when (mismatch is not ArgumentNullException)
        {
            // The key of the clean object lies under the wrong prefix: the object was
            // written where a caller who may not see the document would find it.
            throw new ValidationException(
            [
                new ValidationFailure(nameof(request.StorageKey), mismatch.Message),
            ]);
        }

        // The transaction of the request is opened before the write, so the record of the
        // rendering and the record of its movement land together.
        await unitOfWork.FlushAsync(cancellationToken);

        await documents.AddAsync(document, cancellationToken);

        return new UpdateDocumentRenderHashResponse(
            new DocumentRenderHashView(
                document.DocumentId,
                document.Sha256,
                document.Classification.ToWire(),
                document.TemplateId,
                document.Version,
                document.RenderedAtUtc));
    }

    /// <summary>
    /// The actor of the record, validated against the tenant of the token.
    /// </summary>
    /// <remarks>
    /// A service principal that acts for a human user names that user, and the platform
    /// checks the user is one of the tenant before it records him - an actor of another
    /// tenant is not an actor of this one. A call that names no user is a pure system
    /// call, and the actor is the backend-for-frontend itself.
    /// </remarks>
    private async Task<string> ResolveActorAsync(
        UpdateDocumentRenderHashRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ActorUserId))
        {
            return UpdateDocumentRenderHashRequest.SystemActor;
        }

        var actor = request.ActorUserId.Trim();

        var user = await directory.FindUserAsync(request.TenantId, actor, cancellationToken);

        if (user is null)
        {
            throw new ValidationException(
            [
                new ValidationFailure(
                    nameof(request.ActorUserId),
                    "The actor is not a user of the tenant."),
            ]);
        }

        return actor;
    }
}
