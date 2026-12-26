using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Workflows;

/// <summary>
/// The envelope of a definition, as the reader of the boundary sees it (§2.1).
/// </summary>
/// <remarks>
/// The envelope is read out of the definition in **one** place, so the list of the
/// definitions and the answer of the read of one definition carry the same facts.
/// </remarks>
internal static class WorkflowDefinitionViews
{
    /// <summary>
    /// The definition, as the readers of the boundary see it.
    /// </summary>
    /// <remarks>
    /// The view of a definition is built in **one** place, so the list of the definitions
    /// and the answer of the read of one definition carry the same facts.
    /// </remarks>
    public static WorkflowDefinitionView Of(WorkflowDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        return new WorkflowDefinitionView(
            definition.Id,
            definition.Key,
            definition.Version,
            definition.Name,
            definition.Description,
            definition.IsActive,
            definition.ServiceLevel is { } serviceLevel ? (int)serviceLevel.TotalMinutes : null,
            definition.TenantId,
            definition.CreatedAtUtc,
            EnvelopeOf(definition));
    }

    /// <summary>
    /// The envelope of a definition: its state, the hash of its content, the names of
    /// its activities and the publication of it.
    /// </summary>
    public static WorkflowDefinitionEnvelopeView EnvelopeOf(WorkflowDefinition definition) =>
        new(
            definition.Status.ToContractValue(),
            definition.ContentSha256,
            [.. definition.Activities.Select(activity => activity.Name)],
            definition.Publication.Author,
            definition.Publication.SubmittedAtUtc,
            definition.Publication.ApprovedBy,
            definition.Publication.ApprovedAtUtc,
            definition.Publication.RefusalReason);
}
