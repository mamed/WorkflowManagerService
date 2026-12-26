namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The state of an instance, as the contract of the boundary spells it.
/// </summary>
/// <remarks>
/// The domain knows **seven** states — <c>Draft</c>, <c>Running</c>,
/// <c>WaitingForApproval</c>, <c>Suspended</c>, <c>Completed</c>, <c>Failed</c> and
/// <c>Cancelled</c> — and the contract of the boundary knows **three**. The domain owns
/// the seven states and what they mean; the **spelling** of the three words belongs to
/// the wire, and the wire spells them in the contracts of the boundary.
/// </remarks>
public static class WorkflowInstanceStatusExtensions
{
    /// <summary>
    /// Whether the instance reached its end, one way or the other.
    /// </summary>
    /// <param name="status">The state of the instance.</param>
    public static bool HasEnded(this WorkflowStatus status) =>
        status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Cancelled;
}
