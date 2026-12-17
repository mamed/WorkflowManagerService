namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// What the engine did with a workflow, in the engine's own words.
/// </summary>
/// <remarks>
/// The outcome is data and not an exception. A workflow that faults in the engine has
/// ended, and the platform has to record that end: an exception would roll the request
/// back and leave the instance running for ever, with every later call failing the same
/// way.
/// </remarks>
public sealed record EngineOutcome(EngineExecutionStatus Status, string? Reason = null)
{
    /// <summary>The engine has no workflow for the instance, so it has no opinion.</summary>
    public static EngineOutcome Unknown { get; } = new(EngineExecutionStatus.Unknown);

    /// <summary>The engine's workflow is running.</summary>
    public static EngineOutcome Running { get; } = new(EngineExecutionStatus.Running);

    /// <summary>The engine's workflow waits for something outside the platform.</summary>
    public static EngineOutcome Suspended { get; } = new(EngineExecutionStatus.Suspended);

    /// <summary>The engine's workflow ran to the end.</summary>
    public static EngineOutcome Completed { get; } = new(EngineExecutionStatus.Completed);

    /// <summary>The engine's workflow failed, and this is why.</summary>
    public static EngineOutcome Faulted(string reason) => new(EngineExecutionStatus.Faulted, reason);
}
