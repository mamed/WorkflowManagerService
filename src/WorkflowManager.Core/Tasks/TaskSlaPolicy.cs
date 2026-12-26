namespace WorkflowManager.Core.Tasks;

/// <summary>
/// The rule that says how a task stands against its deadline.
/// </summary>
/// <remarks>
/// The window of the warning is a value of the deployment and not of the frozen baseline:
/// the baseline names the service levels and the escalations, and it does not say how
/// long before the deadline a task is late. The rule is a type of its own so that the
/// value is written once and read everywhere, and a deployment that wants another
/// window writes another policy.
/// </remarks>
public sealed record TaskSlaPolicy(TimeSpan WarningWindow)
{
    /// <summary>
    /// The window the platform uses when the deployment names none: four hours.
    /// </summary>
    public static readonly TaskSlaPolicy Default = new(TimeSpan.FromHours(DefaultWarningWindowHours));

    /// <summary>
    /// The number of hours the deployment may set as the window of the warning.
    /// </summary>
    public const double DefaultWarningWindowHours = 4;

    /// <summary>
    /// The state of a task against its deadline, at a moment.
    /// </summary>
    /// <param name="dueAtUtc">The deadline of the task, when it has one.</param>
    /// <param name="now">The moment the state is read at.</param>
    /// <remarks>
    /// A task without a deadline is never late: there is nothing to be late against.
    /// </remarks>
    public TaskSlaState StateOf(DateTimeOffset? dueAtUtc, DateTimeOffset now)
    {
        if (dueAtUtc is null)
        {
            return TaskSlaState.OnTrack;
        }

        if (now >= dueAtUtc.Value)
        {
            return TaskSlaState.Breached;
        }

        return dueAtUtc.Value - now <= WarningWindow
            ? TaskSlaState.AtRisk
            : TaskSlaState.OnTrack;
    }
}
