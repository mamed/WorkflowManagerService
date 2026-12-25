using WorkflowManager.Core.Email;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Carries a message of the outbox of the mail out to the relay.
/// </summary>
/// <remarks>
/// The transport is a port of the domain, because the mail leaves the process: the relay
/// is an SMTP server, and the platform does not know it — it knows this port. A
/// deployment with no relay registers no transport, and the outbox then holds its
/// messages instead of marking them as carried out and losing them.
/// </remarks>
public interface IEmailTransport
{
    /// <summary>
    /// Carries one message out.
    /// </summary>
    /// <param name="message">The message to carry out.</param>
    /// <param name="cancellationToken">The token of the round.</param>
    /// <returns>
    /// The outcome of the try: it was carried out, it failed and may be tried again, or
    /// it failed for good.
    /// </returns>
    Task<EmailDeliveryOutcome> SendAsync(
        EmailOutboxMessage message,
        CancellationToken cancellationToken);
}

/// <summary>
/// What happened to a message of the outbox when it was carried out.
/// </summary>
public sealed record EmailDeliveryOutcome
{
    private EmailDeliveryOutcome(bool delivered, bool permanent, string? error)
    {
        Delivered = delivered;
        Permanent = permanent;
        Error = error;
    }

    /// <summary>Whether the message was carried out.</summary>
    public bool Delivered { get; }

    /// <summary>
    /// Whether the failure is one that no try again will fix: the address is refused,
    /// the relay says so, and the message is given up on.
    /// </summary>
    public bool Permanent { get; }

    /// <summary>The reason of the failure, when there was one.</summary>
    public string? Error { get; }

    /// <summary>The outcome of a message that was carried out.</summary>
    public static EmailDeliveryOutcome Success() => new(true, false, null);

    /// <summary>
    /// The outcome of a message that failed and may be tried again: the relay was down,
    /// the connection broke, the network was busy.
    /// </summary>
    public static EmailDeliveryOutcome TransientFailure(string error) => new(false, false, error);

    /// <summary>
    /// The outcome of a message that failed for good: no try again will carry it out.
    /// </summary>
    public static EmailDeliveryOutcome PermanentFailure(string error) => new(false, true, error);
}
