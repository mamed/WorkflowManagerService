using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Email;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The store of the outbox of the mail of the CMS.
/// </summary>
/// <remarks>
/// The rows are claimed with a lock that the database skips: two workers that run at the
/// same time never carry the same message out, and a worker that waits for a row that is
/// locked does not wait for it — it carries the next one out.
/// <para>
/// A worker that dies leaves the lease of its message behind, and the message is carried
/// out again when the lease is over: the delivery is then at least once, and the
/// <c>Message-ID</c> of the mail is the same every time.
/// </para>
/// </remarks>
public sealed class EmailOutboxRepository(WorkflowManagerDbContext context) : IEmailOutboxStore
{
    /// <summary>How many messages one round takes at most.</summary>
    public const int MaxBatchSize = 200;

    public async Task AddAsync(EmailOutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var entity = new EmailOutboxEntity();
        message.ApplyTo(entity);

        await context.EmailOutboxs.AddAsync(entity, cancellationToken);
    }

    public async Task<IReadOnlyList<EmailOutboxMessage>> ClaimAsync(
        int batchSize,
        TimeSpan lease,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(batchSize, 1, MaxBatchSize);

        // The claim is one statement: the rows are taken with SKIP LOCKED, they become
        // the work of this worker, they hold the lease, and the number of their tries
        // grows. The statement is atomic, so a worker that dies in the middle of it
        // leaves the rows as they were.
        var entities = await context.EmailOutboxs
            .FromSqlInterpolated($$"""
                UPDATE workflow_mgr.email_outbox AS e
                SET "Status" = 'sending',
                    "Attempts" = e."Attempts" + 1,
                    "LeasedUntilUtc" = {{now}} + {{lease}},
                    "UpdatedAtUtc" = {{now}}
                FROM (
                    SELECT "Id", "TenantId"
                    FROM workflow_mgr.email_outbox
                    WHERE "Status" = 'queued'
                       OR ("Status" = 'failed' AND "NextAttemptAtUtc" <= {{now}})
                       OR ("Status" = 'sending' AND "LeasedUntilUtc" < {{now}})
                    ORDER BY "CreatedAtUtc"
                    LIMIT {{limit}}
                    FOR UPDATE SKIP LOCKED
                ) AS claimable
                WHERE e."Id" = claimable."Id" AND e."TenantId" = claimable."TenantId"
                RETURNING e.*
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task MarkSentAsync(
        Guid id,
        string tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await context.EmailOutboxs
            .Where(message => message.Id == id && message.TenantId == tenantId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(message => message.Status, EmailOutboxStatuses.Sent)
                    .SetProperty(message => message.LeasedUntilUtc, (DateTimeOffset?)null)
                    .SetProperty(message => message.LastError, (string?)null)
                    .SetProperty(message => message.UpdatedAtUtc, now),
                cancellationToken);
    }

    public async Task MarkFailedAsync(
        Guid id,
        string tenantId,
        string error,
        DateTimeOffset nextAttemptAtUtc,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await context.EmailOutboxs
            .Where(message => message.Id == id && message.TenantId == tenantId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(message => message.Status, EmailOutboxStatuses.Failed)
                    .SetProperty(message => message.LeasedUntilUtc, (DateTimeOffset?)null)
                    .SetProperty(message => message.LastError, error)
                    .SetProperty(message => message.NextAttemptAtUtc, nextAttemptAtUtc)
                    .SetProperty(message => message.UpdatedAtUtc, now),
                cancellationToken);
    }

    public async Task MarkDeadLetteredAsync(
        Guid id,
        string tenantId,
        string error,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await context.EmailOutboxs
            .Where(message => message.Id == id && message.TenantId == tenantId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(message => message.Status, EmailOutboxStatuses.DeadLetter)
                    .SetProperty(message => message.LeasedUntilUtc, (DateTimeOffset?)null)
                    .SetProperty(message => message.LastError, error)
                    .SetProperty(message => message.UpdatedAtUtc, now),
                cancellationToken);
    }
}
