namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The state of a definition, as the contract of the boundary spells it.
/// </summary>
/// <remarks>
/// The values are the ones the contract declares — <c>draft</c>,
/// <c>pending_approval</c>, <c>active</c> and <c>deprecated</c> — and not the names of
/// the enumeration: the row of the store and the answer of the boundary carry the same
/// word, and the word is the one of the contract.
/// </remarks>
public static class WorkflowDefinitionStatusExtensions
{
    /// <summary>
    /// The state as the contract spells it.
    /// </summary>
    public static string ToContractValue(this WorkflowDefinitionStatus status) =>
        status switch
        {
            WorkflowDefinitionStatus.Draft => "draft",
            WorkflowDefinitionStatus.PendingApproval => "pending_approval",
            WorkflowDefinitionStatus.Active => "active",
            WorkflowDefinitionStatus.Deprecated => "deprecated",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    /// <summary>
    /// The state the word of the contract names.
    /// </summary>
    /// <remarks>
    /// A row that was written before the envelope existed carries no word: it is a
    /// definition the platform published itself, and it is active.
    /// </remarks>
    public static WorkflowDefinitionStatus ToStatus(this string? value) =>
        value switch
        {
            "draft" => WorkflowDefinitionStatus.Draft,
            "pending_approval" => WorkflowDefinitionStatus.PendingApproval,
            "active" => WorkflowDefinitionStatus.Active,
            "deprecated" => WorkflowDefinitionStatus.Deprecated,
            null or "" => WorkflowDefinitionStatus.Active,
            _ => throw new ArgumentException(
                $"The state of a definition is not one the platform knows: '{value}'.",
                nameof(value)),
        };
}
