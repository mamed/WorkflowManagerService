namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The state of a definition is not one the platform knows.
/// </summary>
/// <remarks>
/// The state of a definition is a word of the contract (<c>draft</c>,
/// <c>pending_approval</c>, <c>active</c> or <c>deprecated</c>), and a row that carries
/// another word is a row that was written by something the platform does not know. The
/// failure is named, so the operator reads which row is broken instead of reading a
/// failure of the serializer.
/// </remarks>
public sealed class WorkflowDefinitionStatusException(string value)
    : Exception($"The state of a workflow definition is not one the platform knows: '{value}'.")
{
    /// <summary>
    /// The word the row carries.
    /// </summary>
    public string Value { get; } = value;
}
