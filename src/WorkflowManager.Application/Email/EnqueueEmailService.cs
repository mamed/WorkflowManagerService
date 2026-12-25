using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Email;

namespace WorkflowManager.Application.Email;

/// <summary>
/// Writes a message of the outbox of the mail: the mail waits to be carried out, and the
/// write happens in the transaction of the request that asks for it.
/// </summary>
/// <remarks>
/// The key of the write is the identity of the message: it travels as the
/// <c>Message-ID</c> of the mail, so a message that is written twice under the same key
/// is one message, and a receiver that sees it twice can tell that it is the same one.
/// </remarks>
public sealed class EnqueueEmailService(IEmailOutboxStore store, IClock clock)
{
    /// <summary>
    /// Queues a mail.
    /// </summary>
    /// <param name="tenantId">The tenant the mail belongs to.</param>
    /// <param name="correspondenceId">The item the mail is about, when it is about one.</param>
    /// <param name="recipient">The address the mail goes to.</param>
    /// <param name="subject">The subject of the mail.</param>
    /// <param name="body">The body of the mail.</param>
    /// <param name="idempotencyKey">The key of the write, and the identity of the mail.</param>
    /// <param name="cancellationToken">The token of the request.</param>
    public async Task<EmailOutboxMessage> EnqueueAsync(
        string tenantId,
        Guid? correspondenceId,
        string recipient,
        string subject,
        string body,
        string idempotencyKey,
        CancellationToken cancellationToken)
    {
        var message = EmailOutboxMessage.Queue(
            Guid.NewGuid(),
            tenantId,
            correspondenceId,
            recipient,
            subject,
            body,
            idempotencyKey,
            clock.UtcNow);

        await store.AddAsync(message, cancellationToken);

        return message;
    }
}
