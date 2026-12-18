namespace WorkflowManager.Core.Auditing;

/// <summary>
/// One invocation of the AI Manager that the platform made.
/// </summary>
/// <remarks>
/// The record says that the platform asked, what kind of work it was, which model
/// answered and how it went. The prompt and the answer are the caller's data and are not
/// copied into the platform's tables: the record says how big the prompt was, not what it
/// said.
/// </remarks>
public sealed record AiManagerInvocation
{
    /// <summary>
    /// The kind of the message the record is written as. It is not an event of the domain,
    /// so it is never carried to the clients.
    /// </summary>
    public const string MessageType = "AiManagerInvocationRecorded";

    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The workflow the step belongs to.</summary>
    public Guid InstanceId { get; init; }

    /// <summary>The step that asked for the evaluation.</summary>
    public string StepKey { get; init; } = string.Empty;

    /// <summary>The kind of work, e.g. "classification".</summary>
    public string? TaskType { get; init; }

    /// <summary>How many characters the prompt had.</summary>
    public int PromptLength { get; init; }

    /// <summary>The model that answered, for traceability.</summary>
    public string? ModelId { get; init; }

    /// <summary>Whether the AI Manager answered.</summary>
    public bool Succeeded { get; init; }

    /// <summary>Why the AI Manager did not answer.</summary>
    public string? FailureReason { get; init; }

    public DateTimeOffset OccurredAtUtc { get; init; }

    public string CorrelationId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;
}
