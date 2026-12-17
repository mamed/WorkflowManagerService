namespace WorkflowManager.Infrastructure.Persistence.Entities;

public sealed class AuditEventEntity
{
    public Guid EventId { get; set; }

    public DateTimeOffset TimestampUtc { get; set; }

    public string TenantId { get; set; } = string.Empty;

    public string CorrelationId { get; set; } = string.Empty;

    public string? ActorUserId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string ResourceType { get; set; } = string.Empty;

    public string ResourceId { get; set; } = string.Empty;

    public string Outcome { get; set; } = string.Empty;

    public string Metadata { get; set; } = "{}";
}

/// <summary>
/// A message that must leave the transaction with the state it describes: the transactional
/// outbox. Written in the same transaction as the state change, delivered afterwards.
/// </summary>
public sealed class OutboxMessageEntity
{
    public Guid Id { get; set; }

    public string MessageType { get; set; } = string.Empty;

    public string Payload { get; set; } = "{}";

    public DateTimeOffset OccurredAtUtc { get; set; }

    public string CorrelationId { get; set; } = string.Empty;

    public string TenantId { get; set; } = string.Empty;

    /// <summary>Pending, Published or Failed.</summary>
    public string Status { get; set; } = "Pending";

    public int Attempts { get; set; }

    public DateTimeOffset? PublishedAtUtc { get; set; }

    public string? LastError { get; set; }
}
