namespace WorkflowManager.Core.Email;

/// <summary>
/// The rules of the outbox of the mail: how many times a message is tried, how long a
/// worker holds it, and how long it waits before the next try.
/// </summary>
/// <remarks>
/// The rules are the ones of the frozen specification (D3 and Annex B): a message that
/// failed five times is given up on and lands in the dead letter, and the pause before
/// the next try grows so a relay that is down does not drown in tries.
/// </remarks>
public static class EmailOutboxPolicy
{
    /// <summary>
    /// How many times a message is carried out before it is given up on.
    /// </summary>
    /// <remarks>
    /// The frozen specification names five: a message that reached five tries is a
    /// message that does not go through, and it waits in the dead letter for a human.
    /// </remarks>
    public const int MaxAttempts = 5;

    /// <summary>
    /// How long a worker holds a message it is carrying out.
    /// </summary>
    /// <remarks>
    /// The lease is what a worker that died leaves behind: the message is carried out
    /// again when the lease is over. A lease that is too short would carry a message out
    /// twice while the first worker is still working on it, so it is longer than the
    /// slowest relay of the deployment.
    /// </remarks>
    public static readonly TimeSpan DefaultLease = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The pause before the first try again: every further pause is twice as long, up to
    /// <see cref="MaxBackoff"/>.
    /// </summary>
    public static readonly TimeSpan BaseBackoff = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The longest pause between two tries: a message that fails for days does not try
    /// again every second.
    /// </summary>
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(60);

    /// <summary>
    /// The pause before the next try of a message that failed.
    /// </summary>
    /// <param name="attempts">
    /// How many times the message was carried out, tries included.
    /// </param>
    /// <remarks>
    /// The pause grows with the number of tries: one minute after the first failure,
    /// two after the second, and so on, up to the longest pause.
    /// </remarks>
    public static TimeSpan BackoffAfter(int attempts)
    {
        if (attempts <= 0)
        {
            return BaseBackoff;
        }

        // The number of minutes is doubled once per try, and the shift is bounded so a
        // message with many tries does not overflow the arithmetic.
        var steps = Math.Min(attempts - 1, 16);

        var minutes = BaseBackoff.TotalMinutes * Math.Pow(2, steps);

        return minutes >= MaxBackoff.TotalMinutes
            ? MaxBackoff
            : TimeSpan.FromMinutes(minutes);
    }
}
