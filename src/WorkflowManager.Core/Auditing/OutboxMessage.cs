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

    /// <summary>
    /// Pending, Published, Failed, or Recorded.
    /// </summary>
    /// <remarks>
    /// A recorded message is not a delivery: it is the trail of something that happened -
    /// an invocation of the AI Manager - and it waits in the outbox to be read.
    /// </remarks>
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

    /// <summary>
    /// A message that is a record and not a delivery: it is written in the transaction of
    /// the request and read afterwards, and it is never carried to the clients.
    /// </summary>
    public static OutboxMessage Record(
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
            Status = RecordedStatus,
        };

    /// <summary>The status of a message that is a record and not a delivery.</summary>
    public const string RecordedStatus = "Recorded";
}
