namespace WorkflowManager.Core.Security;

/// <summary>
/// A single rule inside an <see cref="AccessControlList"/>: one subject, one permission,
/// one effect.
/// </summary>
public sealed class AccessControlEntry
{
    private AccessControlEntry()
    {
    }

    public Guid Id { get; private set; }

    public SubjectType SubjectType { get; private set; }

    /// <summary>User id, group id, or role id, depending on <see cref="SubjectType"/>.</summary>
    public string SubjectId { get; private set; } = string.Empty;

    public PermissionKey PermissionKey { get; private set; } = null!;

    public AclEffect Effect { get; private set; }

    /// <summary>
    /// Tie-breaker used to report which entry decided an evaluation. It never overrides
    /// the rule that Deny beats Allow.
    /// </summary>
    public int Precedence { get; private set; }

    public static AccessControlEntry Create(
        SubjectType subjectType,
        string subjectId,
        PermissionKey permissionKey,
        AclEffect effect,
        int precedence = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subjectId);
        ArgumentNullException.ThrowIfNull(permissionKey);

        return new AccessControlEntry
        {
            Id = Guid.NewGuid(),
            SubjectType = subjectType,
            SubjectId = subjectId.Trim(),
            PermissionKey = permissionKey,
            Effect = effect,
            Precedence = precedence,
        };
    }
    /// <summary>
    /// Rebuilds an access control entry from persisted state.
    /// </summary>
    public static AccessControlEntry Restore(
        Guid id,
        SubjectType subjectType,
        string subjectId,
        PermissionKey permissionKey,
        AclEffect effect,
        int precedence) =>
        new()
        {
            Id = id,
            SubjectType = subjectType,
            SubjectId = subjectId,
            PermissionKey = permissionKey,
            Effect = effect,
            Precedence = precedence,
        };
}
