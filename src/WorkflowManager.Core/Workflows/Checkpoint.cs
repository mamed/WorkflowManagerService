namespace WorkflowManager.Core.Workflows;

/// <summary>
/// A resumable snapshot of a workflow instance at a given step.
/// </summary>
public sealed class Checkpoint
{
    private Checkpoint()
    {
    }

    public Guid Id { get; private set; }

    public Guid InstanceId { get; private set; }

    public string StepKey { get; private set; } = string.Empty;

    /// <summary>Monotonic sequence within the instance, used to order checkpoints.</summary>
    public int Sequence { get; private set; }

    public string? StatePayload { get; private set; }

    /// <summary>Opaque engine bookmark that allows the workflow to be resumed later.</summary>
    public string? EngineBookmark { get; private set; }

    public bool IsResumable { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static Checkpoint Create(
        Guid instanceId,
        string stepKey,
        int sequence,
        string? statePayload,
        string? engineBookmark,
        bool isResumable,
        DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stepKey);
        ArgumentOutOfRangeException.ThrowIfNegative(sequence);

        return new Checkpoint
        {
            Id = Guid.NewGuid(),
            InstanceId = instanceId,
            StepKey = stepKey.Trim(),
            Sequence = sequence,
            StatePayload = statePayload,
            EngineBookmark = engineBookmark,
            IsResumable = isResumable,
            CreatedAtUtc = createdAtUtc,
        };
    }
    /// <summary>
    /// Rebuilds a checkpoint from persisted state.
    /// </summary>
    public static Checkpoint Restore(
        Guid id,
        Guid instanceId,
        string stepKey,
        int sequence,
        string? statePayload,
        string? engineBookmark,
        bool isResumable,
        DateTimeOffset createdAtUtc) =>
        new()
        {
            Id = id,
            InstanceId = instanceId,
            StepKey = stepKey,
            Sequence = sequence,
            StatePayload = statePayload,
            EngineBookmark = engineBookmark,
            IsResumable = isResumable,
            CreatedAtUtc = createdAtUtc,
        };
}
