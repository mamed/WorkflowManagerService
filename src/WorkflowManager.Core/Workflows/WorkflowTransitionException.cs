namespace WorkflowManager.Core.Workflows;

/// <summary>
/// Raised when an operation would move an aggregate into a state its state machine forbids.
/// </summary>
public sealed class WorkflowTransitionException : InvalidOperationException
{
    public WorkflowTransitionException(string message)
        : base(message)
    {
    }

    public WorkflowTransitionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
