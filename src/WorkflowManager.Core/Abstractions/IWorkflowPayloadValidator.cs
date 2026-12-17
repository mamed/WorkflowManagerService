namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Tells whether the payload of a definition is a workflow the engine can read.
/// </summary>
/// <remarks>
/// The payload of a definition is a workflow of the engine, in the engine's own format, so
/// only the engine can tell whether it is readable. The platform asks through this port
/// when a definition is published: a definition that could never run is refused then, and
/// not when an instance of it is started.
/// </remarks>
public interface IWorkflowPayloadValidator
{
    /// <summary>
    /// Reads the payload and says whether the engine can run it.
    /// </summary>
    Task<WorkflowPayloadValidation> ValidateAsync(string payload, CancellationToken cancellationToken);
}

/// <summary>
/// The verdict of the validator: the payload is a workflow the engine can read, or it is
/// not - and then the reason says why.
/// </summary>
public sealed record WorkflowPayloadValidation(bool IsValid, string? Reason)
{
    /// <summary>The payload is a workflow the engine can read.</summary>
    public static WorkflowPayloadValidation Valid { get; } = new(true, null);

    /// <summary>The payload is not a workflow the engine can read, and the reason says why.</summary>
    public static WorkflowPayloadValidation Invalid(string reason) => new(false, reason);
}
