namespace WorkflowManager.Core.Tasks;

/// <summary>
/// The state of a task of the CMS.
/// </summary>
/// <remarks>
/// The states are the ones of the frozen baseline (D16, Annex B): a task is
/// <c>open</c> until an officer takes it, <c>claimed</c> while the officer holds it,
/// <c>in_progress</c> while the officer works on it, and <c>completed</c> or
/// <c>cancelled</c> when it is over. The last two are the states nothing comes out of.
/// </remarks>
public enum CmsTaskStatus
{
    /// <summary>The task is nobody's, and any officer of the queue may take it.</summary>
    Open = 0,

    /// <summary>An officer holds the task and has not started working on it yet.</summary>
    Claimed = 1,

    /// <summary>An officer holds the task and is working on it.</summary>
    InProgress = 2,

    /// <summary>The task is done.</summary>
    Completed = 3,

    /// <summary>The task will not be done.</summary>
    Cancelled = 4,
}

/// <summary>The names of the states of a task, as the contract of the CMS carries them.</summary>
public static class CmsTaskStatuses
{
    public const string Open = "open";
    public const string Claimed = "claimed";
    public const string InProgress = "in_progress";
    public const string Completed = "completed";
    public const string Cancelled = "cancelled";

    /// <summary>The state, as the contract carries it.</summary>
    public static string ToWire(this CmsTaskStatus status) =>
        status switch
        {
            CmsTaskStatus.Open => Open,
            CmsTaskStatus.Claimed => Claimed,
            CmsTaskStatus.InProgress => InProgress,
            CmsTaskStatus.Completed => Completed,
            CmsTaskStatus.Cancelled => Cancelled,
            _ => throw new ArgumentOutOfRangeException(
                nameof(status),
                status,
                "The state of a task is not known."),
        };

    /// <summary>
    /// Reads the state out of the name the contract carries.
    /// </summary>
    public static bool TryParse(string? value, out CmsTaskStatus status)
    {
        switch (value?.Trim())
        {
            case Open:
                status = CmsTaskStatus.Open;
                return true;
            case Claimed:
                status = CmsTaskStatus.Claimed;
                return true;
            case InProgress:
                status = CmsTaskStatus.InProgress;
                return true;
            case Completed:
                status = CmsTaskStatus.Completed;
                return true;
            case Cancelled:
                status = CmsTaskStatus.Cancelled;
                return true;
            default:
                status = default;
                return false;
        }
    }
}
