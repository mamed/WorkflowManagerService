namespace WorkflowManager.Core.Workflows;

/// <summary>
/// An activity of a definition is not one the platform allows (§2.1).
/// </summary>
/// <remarks>
/// The refusal names the activity and the reason, so the operator reads what to change
/// and not only that the definition was refused.
/// </remarks>
public sealed class WorkflowActivityNotAllowedException(int index, string reason)
    : Exception(reason)
{
    /// <summary>Why the activity is not allowed.</summary>
    public string Reason { get; } = reason;

    /// <summary>
    /// The place the activity stands at in the list of the definition.
    /// </summary>
    /// <remarks>
    /// The refusal names the place of the activity and not only the activity: a
    /// definition of ten activities is read by the operator, and a refusal that names
    /// no place sends him looking for the activity that was the problem.
    /// </remarks>
    public int Index { get; } = index;
}
