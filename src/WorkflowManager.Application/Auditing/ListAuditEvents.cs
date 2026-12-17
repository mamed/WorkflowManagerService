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

    public int PageNumber { get; init; } = 1;

    public int PageSize { get; init; } = 50;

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

        if (PageNumber < 1)
        {
            yield return new ValidationFailure(nameof(PageNumber), "A page number starts at 1.");
        }

        if (PageSize is < 1 or > 500)
        {
            yield return new ValidationFailure(nameof(PageSize), "A page holds between 1 and 500 items.");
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
        var records = await reader.ListAsync(
            request.TenantId,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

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
            request.PageNumber,
            request.PageSize,
            total);
    }
}
