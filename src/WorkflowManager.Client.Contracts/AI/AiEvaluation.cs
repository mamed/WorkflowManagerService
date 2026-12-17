namespace WorkflowManager.Client.Contracts.AI;

/// <summary>
/// An evaluation the AI Manager is asked for before a step of a workflow runs.
/// </summary>
/// <remarks>
/// The platform asks for an evaluation and interprets the answer. It never says which
/// model is to answer: the routing of the models is the business of the AI Manager.
/// </remarks>
public sealed record AiEvaluationInstruction
{
    /// <summary>What the AI Manager is asked.</summary>
    public string Prompt { get; init; } = string.Empty;

    /// <summary>A hint about the kind of work, e.g. "classification" or "summarisation".</summary>
    public string? TaskType { get; init; }

    /// <summary>What the workflow knows about the work.</summary>
    public IReadOnlyDictionary<string, string?> Context { get; init; } =
        new Dictionary<string, string?>(StringComparer.Ordinal);

    /// <summary>
    /// Whether a failed evaluation fails the step. The default is true: a step that asks
    /// for an answer and does not get one does not go on.
    /// </summary>
    public bool FatalOnFailure { get; init; } = true;
}

/// <summary>
/// The answer of the AI Manager.
/// </summary>
public sealed record AiEvaluationOutcome
{
    /// <summary>Whether the AI Manager answered.</summary>
    public bool Succeeded { get; init; }

    /// <summary>What the AI Manager answered.</summary>
    public string? Output { get; init; }

    /// <summary>The model that answered, for traceability.</summary>
    public string? ModelId { get; init; }

    /// <summary>Why the AI Manager did not answer.</summary>
    public string? FailureReason { get; init; }
}
