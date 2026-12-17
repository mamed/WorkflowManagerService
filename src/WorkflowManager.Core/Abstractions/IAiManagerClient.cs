namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Calls the AI Manager Service. The Workflow Manager never embeds model routing or agent
/// graph logic: it only asks for an evaluation and interprets the answer.
/// </summary>
public interface IAiManagerClient
{
    Task<AiEvaluationResult> EvaluateAsync(AiEvaluationRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// A request for an AI evaluation or decision-support step.
/// </summary>
public sealed record AiEvaluationRequest
{
    public string Prompt { get; init; } = string.Empty;

    /// <summary>Hint about the kind of work, e.g. "classification" or "summarisation".</summary>
    public string? TaskType { get; init; }

    public IReadOnlyDictionary<string, string?> Context { get; init; } =
        new Dictionary<string, string?>(StringComparer.Ordinal);

    public string CorrelationId { get; init; } = string.Empty;
}

/// <summary>
/// The AI Manager's answer. Failures are reported in the result rather than thrown, so a
/// workflow step can decide whether an AI failure is fatal.
/// </summary>
public sealed record AiEvaluationResult
{
    public bool Succeeded { get; init; }

    public string? Output { get; init; }

    /// <summary>The model that produced the answer, for traceability.</summary>
    public string? ModelId { get; init; }

    public string? FailureReason { get; init; }

    public IReadOnlyDictionary<string, string?> Metadata { get; init; } =
        new Dictionary<string, string?>(StringComparer.Ordinal);
}
