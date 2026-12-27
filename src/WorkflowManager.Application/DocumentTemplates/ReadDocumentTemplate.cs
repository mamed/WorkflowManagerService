using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.DocumentTemplates;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.DocumentTemplates;

/// <summary>
/// Reads one template of the studio and the versions of it.
/// </summary>
public sealed record ReadDocumentTemplateRequest
    : CallerRequestBase, IRequest<ReadDocumentTemplateResponse>, IAuthorizableRequest
{
    /// <summary>The template that is read.</summary>
    public Guid TemplateId { get; init; }

    public string Action => "document_template.read";

    public string ResourceType => "DocumentTemplate";

    public string ResourceId => TemplateId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDocumentTemplateRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn() =>
        [];
}

/// <summary>The template that was read, with its versions.</summary>
public sealed record ReadDocumentTemplateResponse(DocumentTemplateView Template);

/// <summary>
/// Reads one template of the studio and the versions of it.
/// </summary>
public sealed class ReadDocumentTemplateHandler(
    IDocumentTemplateRepository repository,
    IDocumentTemplateVersionRepository versions,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ReadDocumentTemplateRequest, ReadDocumentTemplateResponse>
{
    public async Task<ReadDocumentTemplateResponse> HandleAsync(
        ReadDocumentTemplateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var template = await repository.FindAsync(request.TemplateId, request.TenantId, cancellationToken)
            ?? throw new ResourceNotFoundException($"The template {request.TemplateId} does not exist.");

        // The template of a level the caller may not see is refused without saying
        // whether it exists: the answer of the studio never tells the caller about the
        // templates he may not see.
        await DocumentTemplateClearance.EnsureVisibleAsync(
            aclEvaluator,
            template.Classification,
            request.UserId,
            request.TenantId,
            request.TemplateId.ToString(),
            cancellationToken);

        var rows = await versions.ListForTemplateAsync(
            request.TemplateId,
            request.TenantId,
            cancellationToken);

        return new ReadDocumentTemplateResponse(DocumentTemplateViews.Of(template, rows));
    }
}
