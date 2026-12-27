namespace WorkflowManager.Core.Tasks;

/// <summary>
/// The task is held by another officer, and the caller may not take it.
/// </summary>
/// <remarks>
/// The refusal is a conflict and not a failure: the task is there, and the state of it
/// forbids what the caller asks. The platform answers with a code of its own, so the
/// backend-for-frontend can answer the caller with <c>TASK_ALREADY_CLAIMED</c> and not
/// with a generic conflict.
/// </remarks>
public sealed class TaskAlreadyClaimedException : Exception
{
    /// <summary>The officer that holds the task.</summary>
    public string HolderUserId { get; }

    public TaskAlreadyClaimedException(string message, string holderUserId)
        : base(message)
    {
        HolderUserId = holderUserId;
    }
}

/// <summary>
/// The task is over, and nothing more will happen to it.
/// </summary>
/// <remarks>
/// The refusal is a conflict and not a failure: the task is there, and the state of it
/// forbids what the caller asks. The platform answers with a code of its own, so the
/// backend-for-frontend can tell this refusal from the other ones.
/// </remarks>
public sealed class TaskClosedException : Exception
{
    public TaskClosedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The approval of the task was refused, and the task is not completed.
/// </summary>
public sealed class TaskApprovalRefusedException : Exception
{
    public TaskApprovalRefusedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The context of a step names something the platform does not accept.
/// </summary>
/// <remarks>
/// The context of a step is the input of the caller, and it is read at the boundary of
/// the input: a title that is too long, a stage that is numbered below one, or a level
/// that is not known are refused there, and the work of the step is not raised. The
/// refusal is a fact of the domain and not a failure of the service.
/// </remarks>
public sealed class TaskContextRefusedException : Exception
{
    public TaskContextRefusedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The stage of an approval is refused by the rule of the stages.
/// </summary>
/// <remarks>
/// A stage that is decided by one officer waits for one officer, and a stage that names
/// several would tell the officers that wait for it that they wait for a stage that
/// never waits for them.
/// </remarks>
public sealed class ApprovalStageRefusedException : Exception
{
    public ApprovalStageRefusedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The task is held by another officer, or by nobody at all.
/// </summary>
/// <remarks>
/// Only the officer who holds the task may give it back or complete it, and a task that
/// nobody holds is not the caller's to finish.
/// </remarks>
public sealed class TaskNotHeldException : Exception
{
    public TaskNotHeldException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The escalation of the task is refused: the manager of the task already holds it.
/// </summary>
public sealed class TaskEscalationRefusedException : Exception
{
    public TaskEscalationRefusedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The task was escalated already.
/// </summary>
/// <remarks>
/// The escalation climbs one level and not the whole chart of the organisation.
/// </remarks>
public sealed class TaskAlreadyEscalatedException : Exception
{
    public TaskAlreadyEscalatedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The task is not in the queue the caller asked for.
/// </summary>
/// <remarks>
/// The queue of the officer and the queue of the team are two queues, and a task
/// belongs to one of them: a task of a team is taken out of the queue of the team. The
/// refusal says that the task is not there, and not that it is somewhere else.
/// </remarks>
public sealed class TaskNotInQueueException : Exception
{
    public TaskNotInQueueException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The task waits for the approval of its stage, and it is not over yet.
/// </summary>
/// <remarks>
/// The refusal is a conflict and not a failure: the task is there, and the state of it
/// forbids what the caller asks. The platform answers with a code of its own, so the
/// backend-for-frontend answers the caller with the code its own contract declares for
/// the route.
/// </remarks>
public sealed class TaskAwaitingApprovalException : Exception
{
    public TaskAwaitingApprovalException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The stage of an approval was already decided.
/// </summary>
/// <remarks>
/// A stage that is closed is closed: a second decision on it would rewrite the record of
/// the first one, and the first one is the truth.
/// </remarks>
public sealed class ApprovalStageClosedException : Exception
{
    public ApprovalStageClosedException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The stage before the one the caller wants to decide did not collect its approvals.
/// </summary>
/// <remarks>
/// The stages of a task open one after the other, and a stage opens when the stage
/// before it is satisfied. Deciding on a stage that is not open yet means that the
/// quorum of the stage before it was not collected, and the platform says so with a code
/// of its own: the backend-for-frontend answers the caller with
/// <c>APPROVAL_QUORUM_NOT_MET</c>.
/// </remarks>
public sealed class ApprovalQuorumNotMetException : Exception
{
    /// <summary>The stage that was expected to be satisfied.</summary>
    public int StageNo { get; }

    /// <summary>The number of approvals the stage had collected.</summary>
    public int CollectedCount { get; }

    /// <summary>The number of approvals the stage needs.</summary>
    public int RequiredCount { get; }

    public ApprovalQuorumNotMetException(
        string message,
        int stageNo,
        int collectedCount,
        int requiredCount)
        : base(message)
    {
        StageNo = stageNo;
        CollectedCount = collectedCount;
        RequiredCount = requiredCount;
    }
}

/// <summary>
/// The caller may not decide this stage of the approval.
/// </summary>
/// <remarks>
/// The stage names the officer it is waiting for, and nobody else may decide it.
/// </remarks>
public sealed class ApprovalNotDecidedByCallerException : Exception
{
    public ApprovalNotDecidedByCallerException(string message)
        : base(message)
    {
    }
}
