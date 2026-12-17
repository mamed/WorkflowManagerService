using WorkflowManager.Core.Auditing;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Writes a message that must leave the transaction together with the state it describes.
/// </summary>
public interface IOutboxWriter
{
    Task EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Publishes a message that was written to the outbox.
/// </summary>
public interface IOutboxPublisher
{
    Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken);
}
