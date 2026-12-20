using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The workflow engine behind the domain. Implemented over Elsa Workflows; the domain
/// never sees engine types.
/// </summary>
public interface IWorkflowEngineAdapter
{
    /// <summary>
    /// Starts the workflow of the instance and returns the id the engine gave it.
    /// </summary>
    Task<string> StartAsync(
        WorkflowDefinition definition,
        WorkflowInstance instance,
        CancellationToken cancellationToken);

    /// <summary>
    /// Runs the engine's workflow to the next step and reports what the engine did with it.
    /// </summary>
    /// <remarks>
    /// The outcome is returned and not thrown: a workflow that faults in the engine has
    /// ended, and the platform records that end instead of failing the request.
    /// </remarks>
    Task<EngineOutcome> AdvanceAsync(
        WorkflowInstance instance,
        string stepKey,
        IReadOnlyDictionary<string, string?> context,
        CancellationToken cancellationToken);

    /// <summary>
    /// Continues the engine's workflow and reports what the engine did with it.
    /// </summary>
    Task<EngineOutcome> ResumeAsync(
        WorkflowInstance instance,
        string signal,
        CancellationToken cancellationToken);

    /// <summary>
    /// Stops the engine's workflow of an instance that ended without running.
    /// </summary>
    /// <remarks>
    /// The engine's workflow waits for the platform's steps. When the platform's instance
    /// ends without those steps coming - a gate that was rejected - the engine's workflow
    /// would wait for ever, so it has to be stopped.
    ///
    /// The call reports whether the workflow is no longer running and does not throw: the
    /// decision of the platform is a fact and does not depend on the engine. A workflow
    /// that could not be stopped is a drive that did not happen, and the platform drives
    /// the engine again.
    /// </summary>
    /// <returns>Whether the workflow of the engine is no longer running.</returns>
    Task<bool> CancelAsync(
        WorkflowInstance instance,
        string? reason,
        CancellationToken cancellationToken);

    /// <summary>
    /// The state of the engine's workflow of the instance, or nothing when the engine has
    /// no workflow for it.
    /// </summary>
    /// <remarks>
    /// The job that drives the engine again needs to tell a drive that never happened from
    /// a drive whose outcome was never written: the moment the engine's workflow was last
    /// written tells the two apart.
    /// </remarks>
    Task<EngineState?> GetStateAsync(
        WorkflowInstance instance,
        CancellationToken cancellationToken);
}

/// <summary>
/// The state of the engine's workflow of an instance, in the engine's own words.
/// </summary>
/// <param name="Status">What the engine's workflow is doing.</param>
/// <param name="UpdatedAtUtc">
/// When the engine's workflow was last written. The moment comes from the engine, so two
/// moments of it can be compared without a clock that runs at different speeds.
/// </param>
public sealed record EngineState(EngineExecutionStatus Status, DateTimeOffset? UpdatedAtUtc);

/// <summary>
/// The engine's view of an instance, independent of any engine-specific type.
/// </summary>
public enum EngineExecutionStatus
{
    /// <summary>The engine has no workflow for the instance, so it has no opinion.</summary>
    Unknown = 0,

    Running = 1,

    Suspended = 2,

    Completed = 3,

    Faulted = 4,
}
