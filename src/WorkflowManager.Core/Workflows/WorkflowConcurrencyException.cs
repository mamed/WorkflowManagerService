namespace WorkflowManager.Core.Workflows;

/// <summary>
/// Raised when a workflow was changed by another request while this one was working on
/// it.
/// </summary>
/// <remarks>
/// The write of this request is refused instead of overwriting the change of the other
/// one: a workflow that two requests moved at the same time would end up in a state that
/// neither of them asked for.
/// </remarks>
public sealed class WorkflowConcurrencyException : InvalidOperationException
{
    public WorkflowConcurrencyException(string message)
        : base(message)
    {
    }

    public WorkflowConcurrencyException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
