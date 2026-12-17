using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Publishes the outbox messages that were written but not yet delivered. A message that
/// fails stays pending and is retried, so a publisher outage does not lose the message.
/// </summary>
public sealed class OutboxDispatcher(
    WorkflowManagerDbContext context,
    IEnumerable<IOutboxPublisher> publishers)
{
    public async Task<int> DispatchPendingAsync(int batchSize, CancellationToken cancellationToken)
    {
        // Without a publisher there is nowhere to carry the messages: they stay pending
        // instead of being marked as published and lost.
        if (!publishers.Any())
        {
            return 0;
        }

        var pending = await context.OutboxMessages
            .Where(message => message.Status == "Pending")
            .OrderBy(message => message.OccurredAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        var published = 0;

        foreach (var entity in pending)
        {
            var message = ToDomain(entity);

            try
            {
                foreach (var publisher in publishers)
                {
                    await publisher.PublishAsync(message, cancellationToken);
                }

                entity.Status = "Published";
                entity.PublishedAtUtc = DateTimeOffset.UtcNow;
                published++;
            }
            catch (Exception failure)
            {
                entity.Attempts++;
                entity.LastError = failure.Message;
            }
        }

        await context.SaveChangesAsync(cancellationToken);

        return published;
    }

    private static OutboxMessage ToDomain(OutboxMessageEntity entity) =>
        new()
        {
            Id = entity.Id,
            MessageType = entity.MessageType,
            Payload = entity.Payload,
            OccurredAtUtc = entity.OccurredAtUtc,
            CorrelationId = entity.CorrelationId,
            TenantId = entity.TenantId,
            Status = entity.Status,
            Attempts = entity.Attempts,
        };
}
