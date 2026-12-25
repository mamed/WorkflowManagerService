using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Email;

namespace WorkflowManager.Application.Email;

/// <summary>
/// Carries the messages of the outbox of the mail out to the relay.
/// </summary>
/// <remarks>
/// The round takes the messages that may be carried out now, hands each of them to the
/// transport, and writes down what happened to it. A message that fails is tried again
/// after a pause that grows; a message that failed for good, or that failed too often,
/// is given up on and waits in the dead letter.
/// <para>
/// The round takes the messages with a lock that the database skips, so two workers that
/// run at the same time never carry the same message out. A worker that dies leaves the
/// lease of its message behind, and the message is carried out again when the lease is
/// over — the delivery is then at least once, and the <c>Message-ID</c> of the mail is
/// the same every time, so the receiver can tell the two apart.
/// </para>
/// </remarks>
public sealed class EmailOutboxDispatcher(
    IEmailOutboxStore store,
    IEnumerable<IEmailTransport> transports,
    IClock clock)
{
    /// <summary>How many messages one round carries out at most.</summary>
    public const int MaxBatchSize = 200;

    /// <summary>
    /// Carries the messages of one round out.
    /// </summary>
    /// <param name="batchSize">How many messages the round takes at most.</param>
    /// <param name="lease">How long the worker holds each message.</param>
    /// <param name="cancellationToken">The token of the round.</param>
    /// <returns>How many messages were carried out.</returns>
    public async Task<int> DispatchAsync(
        int batchSize,
        TimeSpan lease,
        CancellationToken cancellationToken)
    {
        // Without a transport there is nowhere to carry the messages: they wait in the
        // outbox instead of being marked as carried out and lost.
        var available = transports.ToArray();

        if (available.Length == 0)
        {
            return 0;
        }

        var limit = Math.Clamp(batchSize, 1, MaxBatchSize);

        var claimed = await store.ClaimAsync(
            limit,
            lease,
            clock.UtcNow,
            cancellationToken);

        var delivered = 0;

        foreach (var message in claimed)
        {
            var outcome = await SendAsync(message, available, cancellationToken);
            var now = clock.UtcNow;

            if (outcome.Delivered)
            {
                await store.MarkSentAsync(message.Id, message.TenantId, now, cancellationToken);
                delivered++;
                continue;
            }

            var error = outcome.Error ?? "The relay refused the message.";

            if (outcome.Permanent || message.Attempts >= EmailOutboxPolicy.MaxAttempts)
            {
                // The message failed for good, or it failed too often: it is given up on
                // and waits in the dead letter.
                await store.MarkDeadLetteredAsync(
                    message.Id,
                    message.TenantId,
                    error,
                    now,
                    cancellationToken);
                continue;
            }

            await store.MarkFailedAsync(
                message.Id,
                message.TenantId,
                error,
                now.Add(EmailOutboxPolicy.BackoffAfter(message.Attempts)),
                now,
                cancellationToken);
        }

        return delivered;
    }

    /// <summary>
    /// Hands one message to the transport, and reads what the relay said about it.
    /// </summary>
    /// <remarks>
    /// A transport that breaks is a relay that did not answer, and a relay that did not
    /// answer is not a relay that refused: the message is tried again.
    /// </remarks>
    private static async Task<EmailDeliveryOutcome> SendAsync(
        EmailOutboxMessage message,
        IReadOnlyList<IEmailTransport> available,
        CancellationToken cancellationToken)
    {
        foreach (var transport in available)
        {
            try
            {
                return await transport.SendAsync(message, cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                return EmailDeliveryOutcome.TransientFailure(failure.Message);
            }
        }

        return EmailDeliveryOutcome.TransientFailure("There was no transport to carry the message out.");
    }
}
