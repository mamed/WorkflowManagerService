namespace WorkflowManager.Core.Security;

/// <summary>
/// The effect of an access control entry. Deny always overrides Allow.
/// </summary>
public enum AclEffect
{
    Allow = 0,
    Deny = 1,
}
