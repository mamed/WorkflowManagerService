using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Auditing;

/// <summary>
/// Reads the invocations of the AI Manager that the platform made.
/// </summary>
/// <remarks>
/// The specification puts the invocations in the outbox, next to the events of the
/// platform. The record of a call says which model answered and how the call went, and it
/// is read behind the same permission as the audit trail: it is a record of what the
/// platform did on behalf of the tenant.
/// </remarks>
public sealed record ListAiInvocationsRequest
    : IRequest<ListAiInvocationsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    /// <summary>
    /// The page the caller asks for. The page number starts at 1 and the size of a page is
    /// bounded; a value outside the bounds is brought inside them.
    /// </summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "Workflow.Audit.Read";

    public string ResourceType => "AiManagerInvocation";

    public string ResourceId => "ai-invocations";

    public string RequiredPermission => PermissionKey.WorkflowAuditRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

/// <summary>
/// One invocation of the AI Manager.
/// </summary>
public sealed record AiManagerInvocationView(
    Guid InvocationId,
    Guid InstanceId,
    string StepKey,
    string? TaskType,
    int PromptLength,
    string? ModelId,
    bool Succeeded,
    string? FailureReason,
    DateTimeOffset OccurredAtUtc,
    string CorrelationId);

public sealed record ListAiInvocationsResponse(
    IReadOnlyList<AiManagerInvocationView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListAiInvocationsHandler(IAiInvocationReader reader)
    : IRequestHandler<ListAiInvocationsRequest, ListAiInvocationsResponse>
{
    public async Task<ListAiInvocationsResponse> HandleAsync(
        ListAiInvocationsRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var records = await reader.ListAsync(request.TenantId, page, cancellationToken);

        var total = await reader.CountAsync(request.TenantId, cancellationToken);

        var items = records
            .Select(record => new AiManagerInvocationView(
                record.Id,
                record.InstanceId,
                record.StepKey,
                record.TaskType,
                record.PromptLength,
                record.ModelId,
                record.Succeeded,
                record.FailureReason,
                record.OccurredAtUtc,
                record.CorrelationId))
            .ToArray();

        return new ListAiInvocationsResponse(
            items,
            page.PageNumber,
            page.PageSize,
            total);
    }
}
