using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Auditing;

/// <summary>
/// Reads the audit trail of the tenant.
/// </summary>
/// <remarks>
/// The trail is written by every request - the ones that were refused as well - and it is
/// read on its own connection, so a record that belongs to a request that was rolled back
/// is still there.
/// </remarks>
public sealed record ListAuditEventsRequest
    : IRequest<ListAuditEventsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    /// <summary>
    /// The page the caller asks for. The page number starts at 1 and the size of a page is
    /// bounded; a value outside the bounds is brought inside them.
    /// </summary>
    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "Workflow.Audit.Read";

    public string ResourceType => "AuditEvent";

    public string ResourceId => "audit";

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
/// One record of the trail.
/// </summary>
public sealed record AuditEventView(
    Guid EventId,
    DateTimeOffset TimestampUtc,
    string TenantId,
    string CorrelationId,
    string? ActorUserId,
    string Action,
    string ResourceType,
    string ResourceId,
    string Outcome,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record ListAuditEventsResponse(
    IReadOnlyList<AuditEventView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListAuditEventsHandler(IAuditReader reader)
    : IRequestHandler<ListAuditEventsRequest, ListAuditEventsResponse>
{
    public async Task<ListAuditEventsResponse> HandleAsync(
        ListAuditEventsRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var records = await reader.ListAsync(request.TenantId, page, cancellationToken);

        var total = await reader.CountAsync(request.TenantId, cancellationToken);

        var items = records
            .Select(record => new AuditEventView(
                record.EventId,
                record.TimestampUtc,
                record.TenantId,
                record.CorrelationId,
                record.ActorUserId,
                record.Action,
                record.ResourceType,
                record.ResourceId,
                record.Outcome.ToString(),
                record.Metadata))
            .ToArray();

        return new ListAuditEventsResponse(
            items,
            page.PageNumber,
            page.PageSize,
            total);
    }
}
