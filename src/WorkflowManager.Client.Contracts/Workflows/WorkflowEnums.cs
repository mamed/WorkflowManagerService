namespace WorkflowManager.Client.Contracts.Workflows;

/// <summary>
/// The lifecycle state of a workflow instance. Mirrors the platform's own states; the
/// values are part of the contract, so they may not change without a version bump.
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

/// <summary>
/// The state of an approval gate.
/// </summary>
public enum ApprovalStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3,
    Expired = 4,
}
