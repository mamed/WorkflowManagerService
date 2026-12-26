namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The publication of a definition of a custom workflow: who wrote it, who approved it,
/// and when.
/// </summary>
/// <remarks>
/// The publication is a part of the definition and not a row of its own: the trail of
/// the tenant records what happened, and the definition itself carries the decision
/// that lets a reader know what the definition is without asking the trail.
/// </remarks>
public sealed record WorkflowDefinitionPublication(
    string Author,
    DateTimeOffset? SubmittedAtUtc = null,
    string? ApprovedBy = null,
    DateTimeOffset? ApprovedAtUtc = null,
    string? RefusalReason = null)
{
    /// <summary>
    /// The publication of a definition nobody wrote yet.
    /// </summary>
    public static WorkflowDefinitionPublication None { get; } = new(string.Empty);
}
