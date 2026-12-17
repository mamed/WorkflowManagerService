namespace WorkflowManager.Core.Security;

/// <summary>
/// Whether an access control list inherits entries from its parent scope.
/// </summary>
public enum InheritanceMode
{
    /// <summary>Entries apply to this scope only; the parent scope is not consulted.</summary>
    Explicit = 0,

    /// <summary>Entries from the parent scope also apply.</summary>
    Hierarchical = 1,
}
