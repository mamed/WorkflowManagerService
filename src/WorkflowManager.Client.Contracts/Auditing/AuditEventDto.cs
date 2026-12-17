namespace WorkflowManager.Client.Contracts.Auditing;

/// <summary>
/// One record of the audit trail of a tenant.
/// </summary>
/// <remarks>
/// The trail is written by every request - the ones that were refused as well - and it
/// says what was changed and who changed it.
/// </remarks>
public sealed record AuditEventDto
{
    public Guid EventId { get; init; }

    public DateTimeOffset TimestampUtc { get; init; }

    public string TenantId { get; init; } = string.Empty;

    /// <summary>Groups every record produced by one logical business operation.</summary>
    public string CorrelationId { get; init; } = string.Empty;

    /// <summary>The user that caused the operation, when known.</summary>
    public string? ActorUserId { get; init; }

    public string Action { get; init; } = string.Empty;

    public string ResourceType { get; init; } = string.Empty;

    public string ResourceId { get; init; } = string.Empty;

    /// <summary>How the operation ended: Succeeded, Denied or Failed.</summary>
    public string Outcome { get; init; } = string.Empty;

    /// <summary>What was changed, in a form that is safe to keep.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}
