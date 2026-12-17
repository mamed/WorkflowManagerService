namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The payload of a definition is not a workflow the engine can read.
/// </summary>
/// <remarks>
/// The platform asks the engine to read the payload when a definition is published, so a
/// broken payload is refused there. A definition that was published before the platform
/// asked can still carry one, and starting an instance of it fails with this - the
/// definition is the problem, not the request.
/// </remarks>
public sealed class WorkflowDefinitionPayloadException(string reason)
    : Exception($"The payload of the definition is not a workflow the engine can read: {reason}")
{
    /// <summary>Why the engine could not read the payload.</summary>
    public string Reason { get; } = reason;
}
