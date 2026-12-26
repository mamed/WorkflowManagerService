namespace WorkflowManager.Core.Workflows;

/// <summary>
/// An activity of a definition is not one the platform allows (§2.1).
/// </summary>
/// <remarks>
/// The refusal names the activity and the reason, so the operator reads what to change
/// and not only that the definition was refused.
/// </remarks>
public sealed class WorkflowActivityNotAllowedException(string reason)
    : Exception(reason)
{
    /// <summary>Why the activity is not allowed.</summary>
    public string Reason { get; } = reason;
}
