using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Signatures;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Signatures;

/// <summary>
/// Reads a page of the signatures of a document (D18).
/// </summary>
/// <remarks>
/// The list holds the records of the levels the caller may see, and the count is the
/// count of the caller: a record of a level the caller may not see is neither listed nor
/// counted (§4.5).
/// </remarks>
public sealed record ListSignatureRecordsRequest
    : CallerRequestBase, IRequest<ListSignatureRecordsResponse>, IAuthorizableRequest
{
    /// <summary>The id of the document whose signatures are asked for.</summary>
    public string DocumentId { get; init; } = string.Empty;

    /// <summary>The number of the page that is asked for.</summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    /// <summary>The size of the page that is asked for.</summary>
    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "signature.listed";

    public string ResourceType => "SignatureRecord";

    /// <summary>The resource of the request is the document whose signatures are read.</summary>
    public string ResourceId => DocumentId;

    public string RequiredPermission => PermissionKey.WorkflowSignatureRecordRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn()
    {
        if (string.IsNullOrWhiteSpace(DocumentId))
        {
            yield return new ValidationFailure(nameof(DocumentId), "A document needs an identity.");
        }
        else if (DocumentId.Trim().Length > SignaturePolicy.DocumentIdMaxLength)
        {
            yield return new ValidationFailure(
                nameof(DocumentId),
                $"The id of a document is at most {SignaturePolicy.DocumentIdMaxLength} characters long.");
        }
    }
}

/// <summary>A page of the signatures of a document.</summary>
public sealed record ListSignatureRecordsResponse(
    IReadOnlyList<SignatureRecordView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads a page of the signatures of a document (D18).
/// </summary>
public sealed class ListSignatureRecordsHandler(
    ISignatureRecordRepository signatures,
    IRenderedDocumentRepository documents,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ListSignatureRecordsRequest, ListSignatureRecordsResponse>
{
    public async Task<ListSignatureRecordsResponse> HandleAsync(
        ListSignatureRecordsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The document whose signatures are asked for: the platform holds the record of
        // the rendering (D36), and a document that is not there has no signatures.
        var document = await documents.FindByDocumentIdAsync(
                request.TenantId,
                request.DocumentId.Trim(),
                cancellationToken)
            ?? throw new ResourceNotFoundException(
                // The same words as the refusal of a document the caller may not see
                // (§4.5): the answer does not say whether the document exists.
                SignatureClearance.NotThere("document", request.DocumentId.Trim()));

        // A document of a level the caller may not see is not there for the caller
        // (§4.5).
        await SignatureClearance.EnsureVisibleAsync(
            aclEvaluator,
            document.Classification,
            request.UserId,
            request.TenantId,
            request.DocumentId.Trim(),
            "document",
            cancellationToken);

        var levels = await SignatureClearance.LevelsVisibleToAsync(
            aclEvaluator,
            request.UserId,
            request.TenantId,
            cancellationToken);

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var result = await signatures.ListByDocumentAsync(
            request.TenantId,
            request.DocumentId.Trim(),
            levels,
            page,
            cancellationToken);

        return new ListSignatureRecordsResponse(
            [.. result.Items.Select(SignatureRecordViews.Of)],
            page.PageNumber,
            page.PageSize,
            result.Total);
    }
}
