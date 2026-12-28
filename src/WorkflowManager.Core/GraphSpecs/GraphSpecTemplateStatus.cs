namespace WorkflowManager.Core.GraphSpecs;

/// <summary>
/// The state of a GraphSpec template of the AI (D6).
/// </summary>
/// <remarks>
/// The vocabulary is the one of the contract of the web client: a template is drafted, it
/// waits for the review of somebody else, it is approved, and it is refused. A template
/// that is not approved may not be used by an item.
/// </remarks>
public enum GraphSpecTemplateStatus
{
    /// <summary>
    /// The state is not one of the four: a broken answer, and not the state of a draft.
    /// </summary>
    Unknown = 0,

    /// <summary>The version is written and waits for the review.</summary>
    Draft,

    /// <summary>The version is in the review and waits for the four eyes.</summary>
    InReview,

    /// <summary>The version is approved and may be used by an item.</summary>
    Approved,

    /// <summary>
    /// The version was refused and is not under review any more: a refused version may
    /// not be decided again, and the next version is a change.
    /// </summary>
    Refused,
}

/// <summary>
/// The states of a GraphSpec template, as the wire carries them.
/// </summary>
public static class GraphSpecTemplateStatuses
{
    /// <summary>The state of a drafted version.</summary>
    public const string Draft = "draft";

    /// <summary>The state of a version that is in the review.</summary>
    public const string InReview = "in_review";

    /// <summary>The state of an approved version.</summary>
    public const string Approved = "approved";

    /// <summary>The state of a refused version.</summary>
    public const string Refused = "refused";

    /// <summary>
    /// The vocabulary of the states: one row per state, with the word the contract
    /// carries.
    /// </summary>
    private static readonly (GraphSpecTemplateStatus Status, string Wire)[] TheVocabulary =
    [
        (GraphSpecTemplateStatus.Draft, Draft),
        (GraphSpecTemplateStatus.InReview, InReview),
        (GraphSpecTemplateStatus.Approved, Approved),
        (GraphSpecTemplateStatus.Refused, Refused),
    ];

    /// <summary>
    /// The name of the state, as the contract carries it.
    /// </summary>
    /// <param name="status">The state of the template.</param>
    /// <returns>The name of the state on the wire.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The state is not one of the four of the vocabulary.
    /// </exception>
    public static string ToWire(this GraphSpecTemplateStatus status)
    {
        foreach (var row in TheVocabulary)
        {
            if (row.Status == status)
            {
                return row.Wire;
            }
        }

        throw new ArgumentOutOfRangeException(
            nameof(status),
            status,
            "The state of a GraphSpec template is not known.");
    }

    /// <summary>
    /// Reads a state from the wire.
    /// </summary>
    /// <remarks>
    /// A state that is not one of the four is a broken answer: it is not read as the
    /// state of a draft, because a template whose state nobody knows is a template
    /// nobody may use.
    /// </remarks>
    /// <param name="value">The state on the wire.</param>
    /// <param name="status">The state that was read.</param>
    /// <returns>Whether the state was one of the four.</returns>
    public static bool TryParse(string? value, out GraphSpecTemplateStatus status)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Draft:
                status = GraphSpecTemplateStatus.Draft;
                return true;
            case InReview:
                status = GraphSpecTemplateStatus.InReview;
                return true;
            case Approved:
                status = GraphSpecTemplateStatus.Approved;
                return true;
            case Refused:
                status = GraphSpecTemplateStatus.Refused;
                return true;
            default:
                status = GraphSpecTemplateStatus.Unknown;
                return false;
        }
    }
}
