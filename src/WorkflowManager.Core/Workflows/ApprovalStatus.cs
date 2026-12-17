namespace WorkflowManager.Core.Workflows;

/// <summary>
/// Lifecycle states of a human-in-the-loop approval gate.
/// </summary>
public enum ApprovalStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3,
    Expired = 4,
}
