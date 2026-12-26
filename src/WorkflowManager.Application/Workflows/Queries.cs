using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// Lists the workflow definitions of the tenant.
/// </summary>
public sealed record ListWorkflowDefinitionsRequest
    : IRequest<ListWorkflowDefinitionsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    /// <summary>
    /// The page the caller asks for. The page number starts at 1 and the size of a page is
    /// bounded; a value outside the bounds is brought inside them.
    /// </summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "Workflow.Definition.Read";

    public string ResourceType => "WorkflowDefinition";

    public string ResourceId => "definitions";

    public string RequiredPermission => PermissionKey.WorkflowDefinitionRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record WorkflowDefinitionView(
    Guid Id,
    string Key,
    int Version,
    string Name,
    string Description,
    bool IsActive,
    int? ServiceLevelMinutes,
    string TenantId,
    DateTimeOffset CreatedAtUtc,
    WorkflowDefinitionEnvelopeView Envelope);

/// <summary>
/// The envelope of a definition (§2.1): the state of the definition, the hash of its
/// content, the names of its activities and the publication of it.
/// </summary>
/// <remarks>
/// The publication is read whole: the one who wrote the draft, the moment it was
/// submitted, the one who approved it, the moment of the approval and the reason of a
/// refusal. A reader that shows half of it cannot tell a draft that waits for the
/// approval from a draft that was refused — and the reason of a refusal is the one
/// thing the author has to read.
/// </remarks>
public sealed record WorkflowDefinitionEnvelopeView(
    string Status,
    string ContentSha256,
    IReadOnlyList<string> Activities,
    string? Author,
    DateTimeOffset? SubmittedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? RefusalReason);

public sealed record ListWorkflowDefinitionsResponse(
    IReadOnlyList<WorkflowDefinitionView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListWorkflowDefinitionsHandler(IWorkflowRepository repository)
    : IRequestHandler<ListWorkflowDefinitionsRequest, ListWorkflowDefinitionsResponse>
{
    public async Task<ListWorkflowDefinitionsResponse> HandleAsync(
        ListWorkflowDefinitionsRequest request,
        CancellationToken cancellationToken)
    {
        // The page is clamped, so a caller that asks for a page of a thousand rows gets the
        // page the platform serves and not a failure.
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var definitions = await repository.ListDefinitionsAsync(
            request.TenantId,
            page,
            cancellationToken);

        var total = await repository.CountDefinitionsAsync(request.TenantId, cancellationToken);

        var items = definitions
            .Select(WorkflowDefinitionViews.Of)
            .ToArray();

        return new ListWorkflowDefinitionsResponse(
            items,
            page.PageNumber,
            page.PageSize,
            total);
    }
}

/// <summary>
/// Lists the workflow instances of one correlation.
/// </summary>
public sealed record ListWorkflowInstancesRequest
    : IRequest<ListWorkflowInstancesResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string CorrelationId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    /// <summary>
    /// The page the caller asks for. The page number starts at 1 and the size of a page is
    /// bounded; a value outside the bounds is brought inside them.
    /// </summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "Workflow.Instance.Read";

    public string ResourceType => "WorkflowInstance";

    public string ResourceId => "instances";

    public string RequiredPermission => PermissionKey.WorkflowInstanceRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(CorrelationId))
        {
            yield return new ValidationFailure(nameof(CorrelationId), "A correlation id is required.");
        }
    }
}

public sealed record WorkflowInstanceView(
    Guid Id,
    Guid DefinitionId,
    int DefinitionVersion,
    string CorrelationId,
    string? ExternalEntityType,
    string? ExternalEntityId,
    string CurrentStepKey,
    WorkflowStatus Status,
    string InitiatedByUserId,
    string TenantId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? FailureReason);

public sealed record ListWorkflowInstancesResponse(
    IReadOnlyList<WorkflowInstanceView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListWorkflowInstancesHandler(IWorkflowRepository repository)
    : IRequestHandler<ListWorkflowInstancesRequest, ListWorkflowInstancesResponse>
{
    public async Task<ListWorkflowInstancesResponse> HandleAsync(
        ListWorkflowInstancesRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var instances = await repository.ListInstancesByCorrelationAsync(
            request.TenantId,
            request.CorrelationId,
            page,
            cancellationToken);

        var total = await repository.CountInstancesByCorrelationAsync(
            request.TenantId,
            request.CorrelationId,
            cancellationToken);

        var items = instances
            .Select(instance => new WorkflowInstanceView(
                instance.Id,
                instance.DefinitionId,
                instance.DefinitionVersion,
                instance.CorrelationId,
                instance.ExternalEntityType,
                instance.ExternalEntityId,
                instance.CurrentStepKey,
                instance.Status,
                instance.InitiatedByUserId,
                instance.TenantId,
                instance.CreatedAtUtc,
                instance.CompletedAtUtc,
                instance.FailureReason))
            .ToArray();

        return new ListWorkflowInstancesResponse(
            items,
            page.PageNumber,
            page.PageSize,
            total);
    }
}
