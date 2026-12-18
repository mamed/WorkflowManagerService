using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Publishes the outbox messages that were written but not yet delivered. A message that
/// fails stays pending and is retried, so a publisher outage does not lose the message.
/// </summary>
/// <remarks>
/// The rows are claimed with a lock that the database skips: two dispatchers that run at
/// the same time never carry the same message out. A message that failed too often is
/// given up on and stays in the table as failed, so one poison message does not stop the
/// messages behind it.
/// </remarks>
public sealed class OutboxDispatcher(
    WorkflowManagerDbContext context,
    IEnumerable<IOutboxPublisher> publishers,
    IClock clock)
{
    /// <summary>How many messages one round carries out at most.</summary>
    public const int MaxBatchSize = 500;

    /// <summary>How many times a message is tried before it is given up on.</summary>
    public const int DefaultMaxAttempts = 5;

    /// <summary>How many characters of the reason of a failure are kept.</summary>
    private const int MaxLastErrorLength = 2048;

    public async Task<int> DispatchPendingAsync(int batchSize, CancellationToken cancellationToken)
    {
        // Without a publisher there is nowhere to carry the messages: they stay pending
        // instead of being marked as published and lost.
        if (!publishers.Any())
        {
            return 0;
        }

        var limit = Math.Clamp(batchSize, 1, MaxBatchSize);

        // The rows are claimed for this round only: the lock is taken with SKIP LOCKED, so
        // a dispatcher that finds the rows locked does not wait for them.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var pending = await context.OutboxMessages
            .FromSqlInterpolated($"""
                SELECT * FROM workflow_mgr.outbox_messages
                WHERE "Status" = 'Pending'
                ORDER BY "OccurredAtUtc"
                LIMIT {limit}
                FOR UPDATE SKIP LOCKED
                """)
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
                entity.PublishedAtUtc = clock.UtcNow;
                published++;
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                entity.Attempts++;
                entity.LastError = Truncate(failure.Message);

                if (entity.Attempts >= DefaultMaxAttempts)
                {
                    // The message is given up on: it stays in the table as failed, and the
                    // next round does not carry it out again.
                    entity.Status = "Failed";
                }
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return published;
    }

    /// <summary>
    /// The reason of a failure, shortened to what the column of the row can hold: a longer
    /// reason would refuse the write of the whole round.
    /// </summary>
    private static string Truncate(string reason) =>
        reason.Length <= MaxLastErrorLength ? reason : reason[..MaxLastErrorLength];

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
