using WorkflowManager.Core.Email;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The store of the outbox of the mail: the rows that say that a mail has to go out and
/// what happened to it.
/// </summary>
public interface IEmailOutboxStore
{
    /// <summary>
    /// Writes a message that waits to be carried out.
    /// </summary>
    Task AddAsync(EmailOutboxMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the messages that may be carried out now, and holds them for this round.
    /// </summary>
    /// <param name="batchSize">How many messages the round takes at most.</param>
    /// <param name="lease">How long the worker holds each message.</param>
    /// <param name="now">The moment of the round.</param>
    /// <param name="cancellationToken">The token of the round.</param>
    /// <remarks>
    /// The rows are claimed with a lock that the database skips, so two workers that run
    /// at the same time never carry the same message out.
    /// </remarks>
    Task<IReadOnlyList<EmailOutboxMessage>> ClaimAsync(
        int batchSize,
        TimeSpan lease,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Records that a message was carried out.
    /// </summary>
    Task MarkSentAsync(
        Guid id,
        string tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Records that a message failed and waits for its next try.
    /// </summary>
    Task MarkFailedAsync(
        Guid id,
        string tenantId,
        string error,
        DateTimeOffset nextAttemptAtUtc,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Records that a message was given up on.
    /// </summary>
    Task MarkDeadLetteredAsync(
        Guid id,
        string tenantId,
        string error,
        DateTimeOffset now,
        CancellationToken cancellationToken);
}
