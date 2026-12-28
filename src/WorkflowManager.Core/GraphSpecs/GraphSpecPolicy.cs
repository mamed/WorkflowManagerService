namespace WorkflowManager.Core.GraphSpecs;

/// <summary>
/// The limits of the group of the GraphSpec templates of the AI (D6).
/// </summary>
/// <remarks>
/// The limits live with the group they belong to: a limit borrowed from another
/// aggregate is a limit that changes when the other aggregate changes.
/// </remarks>
public static class GraphSpecPolicy
{
    /// <summary>The most characters of the name of a template.</summary>
    public const int NameMaxLength = 500;

    /// <summary>
    /// The most bytes of the definition of a template.
    /// </summary>
    /// <remarks>
    /// The definition of a template is the graph the model walks, and it is within the
    /// bounds of the payload of a run: a definition that is bigger than the payload is a
    /// definition that no run may carry. The bound is the 256 KB of the plan.
    /// </remarks>
    public const int DefinitionMaxBytes = 256 * 1024;

    /// <summary>The most characters of the reason of a refusal.</summary>
    public const int RefusalReasonMaxLength = 2000;

    /// <summary>The most templates of a page.</summary>
    public const int MaxPageSize = 200;

    /// <summary>The size of a page when the caller names none.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>The most characters of the identity of a caller that approves.</summary>
    public const int IdentityMaxLength = 128;
}
