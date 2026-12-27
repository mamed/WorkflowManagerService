using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.DocumentTemplates;

/// <summary>
/// Reads a page of the studio of the templates.
/// </summary>
/// <remarks>
/// The studio shows the templates of the tenant that the caller may see: a template of a
/// level the caller may not see is left out of the page, and it is not counted either
/// (§4.5) — the count of the studio is the count of the caller.
/// </remarks>
public sealed record ListDocumentTemplatesRequest
    : CallerRequestBase, IRequest<ListDocumentTemplatesResponse>, IAuthorizableRequest
{
    /// <summary>The number of the page that is asked for.</summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    /// <summary>The size of the page that is asked for.</summary>
    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "document_template.listed";

    public string ResourceType => "DocumentTemplate";

    /// <summary>The list is about the tenant, so the tenant is the resource of it.</summary>
    public string ResourceId => TenantId;

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn() =>
        [];
}

/// <summary>A page of the studio of the templates.</summary>
public sealed record ListDocumentTemplatesResponse(
    IReadOnlyList<DocumentTemplateView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads a page of the studio of the templates.
/// </summary>
public sealed class ListDocumentTemplatesHandler(
    IDocumentTemplateRepository repository,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ListDocumentTemplatesRequest, ListDocumentTemplatesResponse>
{
    public async Task<ListDocumentTemplatesResponse> HandleAsync(
        ListDocumentTemplatesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var levels = await DocumentTemplateClearance.LevelsVisibleToAsync(
            aclEvaluator,
            request.UserId,
            request.TenantId,
            cancellationToken);

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var result = await repository.ListAsync(
            request.TenantId,
            [.. levels.Select(level => level.ToWire())],
            page,
            cancellationToken);

        return new ListDocumentTemplatesResponse(
            [.. result.Items.Select(template => DocumentTemplateViews.Of(template))],
            page.PageNumber,
            page.PageSize,
            result.Total);
    }
}
