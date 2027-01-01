namespace WorkflowManager.Core.Auditing;

/// <summary>
/// An immutable record of one security-relevant or state-changing operation. Audit records
/// are written to a dedicated store and are never mixed with diagnostic logs.
/// </summary>
public sealed record AuditEvent
{
    /// <summary>
    /// The tenant of a record whose caller had no tenant: a request that was refused
    /// before it had a tenant still leaves a record, and the record says that the tenant
    /// of the caller was not known.
    /// </summary>
    public const string UnassignedTenant = "__unassigned__";

    /// <summary>
    /// The resource of a record whose request touched no resource of its own: a request
    /// that reads a collection or that acts on the whole of a kind names no single
    /// resource, and the record still has to exist - a record that names no resource at
    /// all is a record that says nothing about the request.
    /// </summary>
    /// <remarks>
    /// A request that knows the collection it belongs to names it (the collection is the
    /// resource of the record); this placeholder is the net under the requests that name
    /// nothing at all, so that the trail of a request is never silently empty.
    /// </remarks>
    public const string NoResourceOfItsOwn = "__no_resource__";

    public Guid EventId { get; init; } = Guid.NewGuid();

    public DateTimeOffset TimestampUtc { get; init; }

    public string TenantId { get; init; } = string.Empty;

    /// <summary>Groups every record produced by one logical business operation.</summary>
    public string CorrelationId { get; init; } = string.Empty;

    /// <summary>The user that caused the operation, when known.</summary>
    public string? ActorUserId { get; init; }

    public string Action { get; init; } = string.Empty;

    public string ResourceType { get; init; } = string.Empty;

    public string ResourceId { get; init; } = string.Empty;

    public AuditOutcome Outcome { get; init; }

    /// <summary>Sanitized payload or diff of the change. Must not contain secrets.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public static AuditEvent Create(
        string tenantId,
        string correlationId,
        string action,
        string resourceType,
        string resourceId,
        AuditOutcome outcome,
        DateTimeOffset timestampUtc,
        string? actorUserId = null,
        IReadOnlyDictionary<string, string>? metadata = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceType);

        // A request that touched no resource of its own names no resource: the record
        // says so with the placeholder instead of refusing to exist. A record that was
        // refused would hide the very request it is meant to explain - the behaviour of
        // the trail catches the failure of the write and lets the answer of the request
        // stand, so the request succeeds and the trail says nothing about it.
        var resource = string.IsNullOrWhiteSpace(resourceId)
            ? NoResourceOfItsOwn
            : resourceId.Trim();

        return new AuditEvent
        {
            TenantId = tenantId.Trim(),
            CorrelationId = correlationId?.Trim() ?? string.Empty,
            Action = action.Trim(),
            ResourceType = resourceType.Trim(),
            ResourceId = resource,
            Outcome = outcome,
            TimestampUtc = timestampUtc,
            ActorUserId = actorUserId?.Trim(),
            Metadata = metadata is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(metadata, StringComparer.Ordinal),
        };
    }

    /// <summary>
    /// Rebuilds a record from the row it was written to.
    /// </summary>
    /// <remarks>
    /// The id of a record is part of it: a record that is read back carries the id it
    /// was written with, so a caller can point at the very record it read.
    /// </remarks>
    public static AuditEvent Restore(
        Guid eventId,
        string tenantId,
        string correlationId,
        string action,
        string resourceType,
        string resourceId,
        AuditOutcome outcome,
        DateTimeOffset timestampUtc,
        string? actorUserId = null,
        IReadOnlyDictionary<string, string>? metadata = null) =>
        Create(
            tenantId,
            correlationId,
            action,
            resourceType,
            resourceId,
            outcome,
            timestampUtc,
            actorUserId,
            metadata) with
        {
            EventId = eventId,
        };
}
