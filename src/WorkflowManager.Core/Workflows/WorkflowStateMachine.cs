namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The single source of truth for which workflow state changes are legal.
/// </summary>
public static class WorkflowStateMachine
{
    public static bool CanTransition(WorkflowStatus from, WorkflowStatus to) => (from, to) switch
    {
        (WorkflowStatus.Draft, WorkflowStatus.Running) => true,
        (WorkflowStatus.Running, WorkflowStatus.WaitingForApproval) => true,
        (WorkflowStatus.Running, WorkflowStatus.Suspended) => true,
        (WorkflowStatus.Running, WorkflowStatus.Completed) => true,
        (WorkflowStatus.Running, WorkflowStatus.Failed) => true,
        (WorkflowStatus.Running, WorkflowStatus.Cancelled) => true,
        (WorkflowStatus.WaitingForApproval, WorkflowStatus.Running) => true,
        (WorkflowStatus.WaitingForApproval, WorkflowStatus.Completed) => true,
        (WorkflowStatus.WaitingForApproval, WorkflowStatus.Failed) => true,
        (WorkflowStatus.WaitingForApproval, WorkflowStatus.Cancelled) => true,
        (WorkflowStatus.Suspended, WorkflowStatus.Running) => true,
        // The engine decides whether a workflow runs on or ends, so a suspended workflow
        // may end: the engine can finish it while the platform waits for it.
        (WorkflowStatus.Suspended, WorkflowStatus.Completed) => true,
        (WorkflowStatus.Suspended, WorkflowStatus.Failed) => true,
        (WorkflowStatus.Suspended, WorkflowStatus.Cancelled) => true,
        _ => false,
    };

    public static bool IsTerminal(WorkflowStatus status) =>
        status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled;
}
