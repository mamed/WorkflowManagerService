using System.Text.Json;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Requests;

/// <summary>
/// Puts the domain events an aggregate raised into the outbox, so they are published
/// reliably and in the same transaction as the state change that caused them.
/// </summary>
public sealed class DomainEventOutbox(IOutboxWriter outboxWriter)
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Writes one outbox message per event and clears the events from the aggregate, so an
    /// aggregate does not publish the same event twice.
    /// </summary>
    public async Task PublishAsync(
        AggregateRoot aggregate,
        string tenantId,
        string correlationId,
        DateTimeOffset occurredAtUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(aggregate);

        foreach (var domainEvent in aggregate.DomainEvents)
        {
            await outboxWriter.EnqueueAsync(
                OutboxMessage.Create(
                    domainEvent.GetType().Name,
                    // The runtime type is what carries the event's own fields; serializing
                    // the declared type would drop them.
                    JsonSerializer.Serialize(domainEvent, domainEvent.GetType(), SerializerOptions),
                    occurredAtUtc,
                    correlationId,
                    tenantId),
                cancellationToken);
        }

        aggregate.ClearDomainEvents();
    }
}
