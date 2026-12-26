namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The state of a definition of a custom workflow (§2.1).
/// </summary>
/// <remarks>
/// The states are the ones the contract of the boundary declares: a definition is
/// drafted, it waits for the approval of somebody else, it is published, and it is
/// deprecated when it is not published any more. A published definition is immutable
/// and hashed, and a deprecated one is not published any more but is never deleted.
/// </remarks>
public enum WorkflowDefinitionStatus
{
    /// <summary>The definition is written and may be changed.</summary>
    Draft = 0,

    /// <summary>The definition waits for the decision of an approver.</summary>
    PendingApproval = 1,

    /// <summary>The definition is published: it is immutable and it is hashed.</summary>
    Active = 2,

    /// <summary>The definition is not published any more.</summary>
    Deprecated = 3,
}
