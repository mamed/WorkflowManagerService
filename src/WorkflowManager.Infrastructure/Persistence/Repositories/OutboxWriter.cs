using System.Text.Json;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Writes outbox messages. The message is only tracked here: it is committed with the state
/// change it describes, in the transaction the unit of work owns.
/// </summary>
public sealed class OutboxWriter(WorkflowManagerDbContext context) : IOutboxWriter
{
    public Task EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        context.OutboxMessages.Add(new OutboxMessageEntity
        {
            Id = message.Id,
            MessageType = message.MessageType,
            Payload = message.Payload,
            OccurredAtUtc = message.OccurredAtUtc,
            CorrelationId = message.CorrelationId,
            TenantId = message.TenantId,
            Status = message.Status,
            Attempts = message.Attempts,
        });

        return Task.CompletedTask;
    }
}
