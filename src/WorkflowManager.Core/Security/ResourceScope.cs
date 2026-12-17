namespace WorkflowManager.Core.Security;

/// <summary>
/// The scope a permission is evaluated against. Scopes nest from the widest to the
/// narrowest: Tenant -> WorkflowDefinition -> WorkflowInstance -> Step/ApprovalTask.
/// </summary>
public enum ResourceScope
{
    Tenant = 0,
    WorkflowDefinition = 1,
    WorkflowInstance = 2,
    Step = 3,
    ApprovalTask = 4,
    Domain = 5,
}
