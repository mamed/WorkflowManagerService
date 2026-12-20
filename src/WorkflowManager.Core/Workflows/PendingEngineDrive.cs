namespace WorkflowManager.Core.Workflows;

/// <summary>
/// What the platform asked the engine to do.
/// </summary>
public enum EngineDriveAction
{
    /// <summary>The workflow of the engine runs to the next step.</summary>
    Advance = 0,

    /// <summary>The workflow of the engine continues.</summary>
    Resume = 1,

    /// <summary>The workflow of the engine is stopped.</summary>
    Stop = 2,
}

/// <summary>
/// A drive of the engine that the platform asked for and that is still open.
/// </summary>
/// <remarks>
/// The platform commits its decision first and drives the engine afterwards: the engine
/// keeps its own tables and writes them with its own transaction, so a drive inside the
/// transaction of the platform could leave the two apart - the engine's workflow would be
/// over while the platform still waits for a decision that was never written.
///
/// A drive that fails leaves the platform committed, and the drive is recorded here so
/// that a job can drive the engine again. The record carries what the drive needs - the
/// action, the target and the context - and the state the engine was in before the drive:
/// the job tells a drive that never happened from a drive whose outcome was never written
/// by comparing the state of the engine with the state it had before.
/// </remarks>
public sealed record PendingEngineDrive
{
    /// <summary>What the platform asked the engine to do.</summary>
    public EngineDriveAction Action { get; init; }

    /// <summary>The step the workflow of the engine runs to, when the drive advances it.</summary>
    public string? StepKey { get; init; }

    /// <summary>The signal the workflow of the engine is continued with.</summary>
    public string? Signal { get; init; }

    /// <summary>Why the workflow of the engine is stopped, when the drive stops it.</summary>
    public string? Reason { get; init; }

    /// <summary>The context the step of the engine runs with.</summary>
    public IReadOnlyDictionary<string, string?> Context { get; init; } =
        new Dictionary<string, string?>(StringComparer.Ordinal);

    /// <summary>When the platform asked for the drive.</summary>
    public DateTimeOffset RequestedAtUtc { get; init; }

    /// <summary>
    /// When the engine's workflow was last written before the drive was asked for.
    /// </summary>
    /// <remarks>
    /// The moment comes from the engine and not from the platform, so the job compares two
    /// moments of the same clock: a clock that runs at different speeds on two hosts does
    /// not make the job drive a workflow twice.
    /// </remarks>
    public DateTimeOffset? EngineUpdatedAtUtc { get; init; }

    /// <summary>
    /// The drive that runs the workflow of the engine to the next step.
    /// </summary>
    public static PendingEngineDrive AdvanceTo(
        string stepKey,
        IReadOnlyDictionary<string, string?> context,
        DateTimeOffset requestedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stepKey);
        ArgumentNullException.ThrowIfNull(context);

        return new PendingEngineDrive
        {
            Action = EngineDriveAction.Advance,
            StepKey = stepKey,
            Context = context,
            RequestedAtUtc = requestedAtUtc,
        };
    }

    /// <summary>
    /// The drive that continues the workflow of the engine.
    /// </summary>
    public static PendingEngineDrive Resume(string signal, DateTimeOffset requestedAtUtc) =>
        new()
        {
            Action = EngineDriveAction.Resume,
            Signal = signal,
            RequestedAtUtc = requestedAtUtc,
        };

    /// <summary>
    /// The drive that stops the workflow of the engine.
    /// </summary>
    public static PendingEngineDrive Stop(string? reason, DateTimeOffset requestedAtUtc) =>
        new()
        {
            Action = EngineDriveAction.Stop,
            Reason = reason,
            RequestedAtUtc = requestedAtUtc,
        };

    /// <summary>
    /// The same drive, with the state the engine was in before it was asked for.
    /// </summary>
    public PendingEngineDrive WithEngineState(DateTimeOffset? engineUpdatedAtUtc) =>
        this with { EngineUpdatedAtUtc = engineUpdatedAtUtc };
}
