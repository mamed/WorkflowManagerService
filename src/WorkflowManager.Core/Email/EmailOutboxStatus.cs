namespace WorkflowManager.Core.Email;

/// <summary>
/// The state of a message of the outbox of the mail.
/// </summary>
/// <remarks>
/// The states are the ones of the frozen specification (D3): <c>queued → sending → sent |
/// failed</c>, a failed message is tried again (<c>failed → sending</c>) or given up on
/// (<c>failed → dead_letter</c>), and <c>sent</c> and <c>dead_letter</c> are the two
/// states nothing comes out of.
/// </remarks>
public enum EmailOutboxStatus
{
    /// <summary>The message waits to be carried out.</summary>
    Queued = 0,

    /// <summary>
    /// The message is being carried out by one worker, and it holds a lease: a worker
    /// that died leaves the lease behind, and the lease is what the recovery looks at.
    /// </summary>
    Sending = 1,

    /// <summary>The message was carried out.</summary>
    Sent = 2,

    /// <summary>
    /// The message failed and is waiting for its next try, or it is given up on.
    /// </summary>
    Failed = 3,

    /// <summary>
    /// The message was given up on: it failed for good, or it failed too often. Nothing
    /// comes out of it any more.
    /// </summary>
    DeadLetter = 4,
}

/// <summary>The names of the states of the outbox, as the frozen specification writes them.</summary>
public static class EmailOutboxStatuses
{
    /// <summary>The name of the state of a message that waits to be carried out.</summary>
    public const string Queued = "queued";

    /// <summary>The name of the state of a message that is being carried out.</summary>
    public const string Sending = "sending";

    /// <summary>The name of the state of a message that was carried out.</summary>
    public const string Sent = "sent";

    /// <summary>The name of the state of a message that failed and waits for its next try.</summary>
    public const string Failed = "failed";

    /// <summary>The name of the state of a message that was given up on.</summary>
    public const string DeadLetter = "dead_letter";

    /// <summary>The name of the state, as the table of the outbox carries it.</summary>
    public static string ToWire(this EmailOutboxStatus status) =>
        status switch
        {
            EmailOutboxStatus.Queued => Queued,
            EmailOutboxStatus.Sending => Sending,
            EmailOutboxStatus.Sent => Sent,
            EmailOutboxStatus.Failed => Failed,
            EmailOutboxStatus.DeadLetter => DeadLetter,
            _ => throw new ArgumentOutOfRangeException(
                nameof(status),
                status,
                "The state of a message of the outbox is not known."),
        };

    /// <summary>
    /// Reads the state of a message out of the name the table of the outbox carries.
    /// </summary>
    public static bool TryParse(string? value, out EmailOutboxStatus status)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Queued:
                status = EmailOutboxStatus.Queued;
                return true;
            case Sending:
                status = EmailOutboxStatus.Sending;
                return true;
            case Sent:
                status = EmailOutboxStatus.Sent;
                return true;
            case Failed:
                status = EmailOutboxStatus.Failed;
                return true;
            case DeadLetter:
                status = EmailOutboxStatus.DeadLetter;
                return true;
            default:
                status = default;
                return false;
        }
    }
}
