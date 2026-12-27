namespace WorkflowManager.Core.Tasks;

/// <summary>
/// How a task stands against its deadline.
/// </summary>
/// <remarks>
/// The state is **computed** and never stored as a truth of its own: a deadline passes
/// without a write, so a stored state would lie between two writes. The state a caller
/// reads is the one the clock and the deadline give at the moment of the read.
/// </remarks>
public enum TaskSlaState
{
    /// <summary>The deadline is far enough away.</summary>
    OnTrack = 0,

    /// <summary>The deadline is close: the task is late before it is late.</summary>
    AtRisk = 1,

    /// <summary>The deadline has passed.</summary>
    Breached = 2,
}

/// <summary>The names of the states of the service level, as the contract carries them.</summary>
public static class TaskSlaStates
{
    public const string OnTrack = "on_track";
    public const string AtRisk = "at_risk";
    public const string Breached = "breached";

    /// <summary>The state, as the contract carries it.</summary>
    public static string ToWire(this TaskSlaState state) =>
        state switch
        {
            TaskSlaState.OnTrack => OnTrack,
            TaskSlaState.AtRisk => AtRisk,
            TaskSlaState.Breached => Breached,
            _ => throw new ArgumentOutOfRangeException(
                nameof(state),
                state,
                "The state of the service level is not known."),
        };
}
