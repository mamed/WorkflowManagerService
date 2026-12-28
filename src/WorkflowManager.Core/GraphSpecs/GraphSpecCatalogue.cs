namespace WorkflowManager.Core.GraphSpecs;

/// <summary>
/// The catalogue of the GraphSpec templates of the AI (D6).
/// </summary>
/// <remarks>
/// The plan of the frozen baseline names **three** templates of the AI: the intake and
/// the classification, the draft and the answer in the two languages, and the suggestions
/// of the linked items — which are read only.
/// <para>
/// The catalogue lives in the Core of the platform and the backend-for-frontend holds its
/// own copy of it (the strict SOA): a run may only name a template of the catalogue.
/// </para>
/// </remarks>
public static class GraphSpecCatalogue
{
    /// <summary>The template of the intake and of the classification.</summary>
    public const string TheIntakeTemplate = "ocr_intake_classification";

    /// <summary>The template of the draft and of the answer in the two languages.</summary>
    public const string TheDraftTemplate = "bilingual_draft_reply";

    /// <summary>The template of the suggestions of the linked items.</summary>
    public const string TheSuggestionsTemplate = "linked_suggestions";

    /// <summary>The three templates of the plan, in the order the plan names them.</summary>
    public static IReadOnlyList<string> TheTemplates { get; } =
        [TheIntakeTemplate, TheDraftTemplate, TheSuggestionsTemplate];

    /// <summary>
    /// Whether the catalogue knows the template of that name.
    /// </summary>
    /// <param name="name">The name of the template.</param>
    /// <returns>Whether the name is one of the three of the catalogue.</returns>
    public static bool Holds(string? name) =>
        name is not null && TheTemplates.Contains(name.Trim(), StringComparer.Ordinal);
}
