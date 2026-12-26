namespace WorkflowManager.Core.Tasks;

/// <summary>
/// The queues of the tasks and of the approvals, as the platform names them.
/// </summary>
/// <remarks>
/// The name of a queue is the **resource** of the evaluation of the clearance: the
/// clearance of a caller is asked for the queue he reads, and not for the caller
/// himself.
/// </remarks>
public static class TaskQueues
{
    /// <summary>The queue of the officer: the tasks nobody holds and the ones it holds.</summary>
    public const string OfTheOfficer = "queue-of-the-officer";

    /// <summary>The queue of the teams: the tasks of the teams the officer belongs to.</summary>
    public const string OfTheTeams = "queue-of-the-teams";

    /// <summary>The queue of the approvals: the stages that wait for the officer.</summary>
    public const string OfTheApprovals = "queue-of-the-approvals";
}
