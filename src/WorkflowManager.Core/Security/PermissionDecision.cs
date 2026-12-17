namespace WorkflowManager.Core.Security;

/// <summary>
/// The outcome of a permission evaluation, including which entry decided it so the
/// decision can be explained and audited.
/// </summary>
public sealed record PermissionDecision
{
    public bool IsAllowed { get; init; }

    /// <summary>The effect that decided the outcome.</summary>
    public AclEffect Effect { get; init; }

    public string Reason { get; init; } = string.Empty;

    public Guid? DecidedByAclId { get; init; }

    public Guid? DecidedByAceId { get; init; }

    public static PermissionDecision Allow(string reason, Guid? aclId = null, Guid? aceId = null) =>
        new()
        {
            IsAllowed = true,
            Effect = AclEffect.Allow,
            Reason = reason,
            DecidedByAclId = aclId,
            DecidedByAceId = aceId,
        };

    public static PermissionDecision Deny(string reason, Guid? aclId = null, Guid? aceId = null) =>
        new()
        {
            IsAllowed = false,
            Effect = AclEffect.Deny,
            Reason = reason,
            DecidedByAclId = aclId,
            DecidedByAceId = aceId,
        };
}
