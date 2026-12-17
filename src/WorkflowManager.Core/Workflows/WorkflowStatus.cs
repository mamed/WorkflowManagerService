namespace WorkflowManager.Core.Workflows;

/// <summary>
/// Lifecycle states of a workflow instance. Completed, Failed and Cancelled are terminal.
/// </summary>
public enum WorkflowStatus
{
    Draft = 0,
    Running = 1,
    WaitingForApproval = 2,
    Suspended = 3,
    Completed = 4,
    Failed = 5,
    Cancelled = 6,
}
