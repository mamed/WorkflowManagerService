namespace WorkflowManager.Core.Auditing;

/// <summary>
/// A message that is written in the same transaction as the state change it describes and
/// published afterwards. This is what makes "state changed" and "the world was told"
/// survive a crash between the two.
/// </summary>
public sealed record OutboxMessage
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The domain event type, e.g. "WorkflowStartedEvent".</summary>
    public string MessageType { get; init; } = string.Empty;

    /// <summary>The serialized payload.</summary>
    public string Payload { get; init; } = "{}";

    public DateTimeOffset OccurredAtUtc { get; init; }

    public string CorrelationId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    /// <summary>Pending, Published or Failed.</summary>
    public string Status { get; init; } = "Pending";

    public int Attempts { get; init; }

    public static OutboxMessage Create(
        string messageType,
        string payload,
        DateTimeOffset occurredAtUtc,
        string correlationId,
        string tenantId) =>
        new()
        {
            MessageType = messageType,
            Payload = payload,
            OccurredAtUtc = occurredAtUtc,
            CorrelationId = correlationId,
            TenantId = tenantId,
            Status = "Pending",
        };
}
