namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The part of a definition that the CMS owns: its activities, its state, its hash and
/// its publication (§2.1).
/// </summary>
/// <remarks>
/// The envelope is the one shape that carries the facts of the frozen baseline, so the
/// factory of the domain and the mapping of the store both take it and do not each
/// carry a list of the same fields.
/// </remarks>
public sealed record WorkflowDefinitionEnvelope(
    IReadOnlyList<WorkflowActivity> Activities,
    WorkflowDefinitionStatus Status,
    string ContentSha256,
    WorkflowDefinitionPublication Publication)
{
    /// <summary>
    /// The envelope of a definition that carries nothing yet.
    /// </summary>
    public static WorkflowDefinitionEnvelope Empty { get; } = new(
        [],
        WorkflowDefinitionStatus.Active,
        string.Empty,
        WorkflowDefinitionPublication.None);

    /// <summary>
    /// The envelope of a draft: the activities it carries and the author that wrote it.
    /// </summary>
    public static WorkflowDefinitionEnvelope Draft(
        IReadOnlyList<WorkflowActivity> activities,
        string author,
        string name) =>
        new(
            activities,
            WorkflowDefinitionStatus.Draft,
            WorkflowContentHash.Of(name, activities),
            new WorkflowDefinitionPublication(author));
}
