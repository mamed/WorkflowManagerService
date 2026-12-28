using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.GraphSpecs;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.GraphSpecs;

/// <summary>
/// Reads one GraphSpec template of the AI.
/// </summary>
public sealed record ReadGraphSpecTemplateRequest
    : CallerRequestBase, IRequest<ReadGraphSpecTemplateResponse>, IAuthorizableRequest
{
    /// <summary>The template that is read.</summary>
    public Guid TemplateId { get; init; }

    public string Action => "graph_spec_template.read";

    public string ResourceType => "GraphSpecTemplate";

    public string ResourceId => TemplateId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowGraphSpecRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn() =>
        [];
}

/// <summary>The template that was read.</summary>
public sealed record ReadGraphSpecTemplateResponse(GraphSpecTemplateView Template);

/// <summary>
/// Reads one GraphSpec template of the AI.
/// </summary>
public sealed class ReadGraphSpecTemplateHandler(IGraphSpecTemplateRepository repository)
    : IRequestHandler<ReadGraphSpecTemplateRequest, ReadGraphSpecTemplateResponse>
{
    public async Task<ReadGraphSpecTemplateResponse> HandleAsync(
        ReadGraphSpecTemplateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var template = await repository.FindAsync(request.TemplateId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"The template {request.TemplateId} does not exist.");

        return new ReadGraphSpecTemplateResponse(GraphSpecTemplateViews.Of(template));
    }
}

/// <summary>
/// Reads a page of the GraphSpec templates of the AI.
/// </summary>
public sealed record ListGraphSpecTemplatesRequest
    : CallerRequestBase, IRequest<ListGraphSpecTemplatesResponse>, IAuthorizableRequest
{
    /// <summary>The number of the page that is asked for.</summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    /// <summary>The size of the page that is asked for.</summary>
    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "graph_spec_template.listed";

    public string ResourceType => "GraphSpecTemplate";

    /// <summary>The list is about the tenant, so the tenant is the resource of it.</summary>
    public string ResourceId => TenantId;

    public string RequiredPermission => PermissionKey.WorkflowGraphSpecRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn() =>
        [];
}

/// <summary>A page of the GraphSpec templates of the AI.</summary>
public sealed record ListGraphSpecTemplatesResponse(
    IReadOnlyList<GraphSpecTemplateView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads a page of the GraphSpec templates of the AI.
/// </summary>
public sealed class ListGraphSpecTemplatesHandler(IGraphSpecTemplateRepository repository)
    : IRequestHandler<ListGraphSpecTemplatesRequest, ListGraphSpecTemplatesResponse>
{
    public async Task<ListGraphSpecTemplatesResponse> HandleAsync(
        ListGraphSpecTemplatesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var result = await repository.ListAsync(request.TenantId, page, cancellationToken);

        return new ListGraphSpecTemplatesResponse(
            [.. result.Items.Select(template => GraphSpecTemplateViews.Of(template))],
            page.PageNumber,
            page.PageSize,
            result.Total);
    }
}
