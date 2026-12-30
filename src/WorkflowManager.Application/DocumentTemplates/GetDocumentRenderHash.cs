using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.DocumentTemplates;

/// <summary>
/// Reads the hash of the rendering of a document (A-20).
/// </summary>
/// <remarks>
/// The platform writes no byte of the document (D17): it holds the **record** of the
/// rendering (D36), and the record carries the hash of the bytes of the document. This
/// route reads that hash, and it is the read the backend-for-frontend relays with the
/// token of the caller.
/// <para>
/// The read is **tenant and ACL filtered** (§4.5): the document of a level the caller may
/// not see is not there for the caller, and the refusal carries the same words as the
/// refusal of a document that was never rendered, so a caller learns nothing about a
/// document it may not see.
/// </para>
/// </remarks>
public sealed record GetDocumentRenderHashRequest
    : CallerRequestBase, IRequest<GetDocumentRenderHashResponse>, IAuthorizableRequest
{
    /// <summary>The id of the document whose rendering is read.</summary>
    public string DocumentId { get; init; } = string.Empty;

    public string Action => "document.render_hash.read";

    public string ResourceType => "Document";

    public string ResourceId => DocumentId;

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn()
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
    }
}

/// <summary>The hash of the rendering of the document that was read.</summary>
public sealed record GetDocumentRenderHashResponse(DocumentRenderHashView RenderHash);

/// <summary>
/// The hash of the rendering of a document, as the readers of the route see it.
/// </summary>
/// <param name="DocumentId">The id of the document.</param>
/// <param name="Sha256">The hash of the bytes of the rendering.</param>
/// <param name="Classification">The level of the rendering: the level of the template it was rendered from.</param>
/// <param name="TemplateId">The template the document was rendered from.</param>
/// <param name="Version">The number of the version of the template.</param>
/// <param name="RenderedAtUtc">The moment the document was rendered.</param>
public sealed record DocumentRenderHashView(
    string DocumentId,
    string Sha256,
    string Classification,
    Guid TemplateId,
    int Version,
    DateTimeOffset RenderedAtUtc);

/// <summary>
/// Reads the hash of the rendering of a document (A-20).
/// </summary>
public sealed class GetDocumentRenderHashHandler(
    IRenderedDocumentRepository documents,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<GetDocumentRenderHashRequest, GetDocumentRenderHashResponse>
{
    public async Task<GetDocumentRenderHashResponse> HandleAsync(
        GetDocumentRenderHashRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The record of the rendering is the platform's (D36), and it is what carries the
        // hash of the document. A document that was never rendered has no hash.
        var document = await documents.FindByDocumentIdAsync(
                request.TenantId,
                request.DocumentId.Trim(),
                cancellationToken)
            ?? throw new ResourceNotFoundException(NotThere(request.DocumentId.Trim()));

        // A document of a level the caller may not see is not there for the caller
        // (§4.5): the refusal carries the same words as the refusal of a document that
        // was never rendered, so the two cannot be told apart.
        var levels = await DocumentTemplateClearance.LevelsVisibleToAsync(
            aclEvaluator,
            request.UserId,
            request.TenantId,
            cancellationToken);

        if (!levels.Contains(document.Classification))
        {
            throw new ResourceNotFoundException(NotThere(request.DocumentId.Trim()));
        }

        return new GetDocumentRenderHashResponse(
            new DocumentRenderHashView(
                document.DocumentId,
                document.Sha256,
                document.Classification.ToWire(),
                document.TemplateId,
                document.Version,
                document.RenderedAtUtc));
    }

    /// <summary>
    /// The words of a refusal that does not say whether the document exists.
    /// </summary>
    private static string NotThere(string documentId) =>
        $"The document '{documentId}' is not there.";
}
