namespace WorkflowManager.Core.Security;

/// <summary>
/// Links a user to a platform role, e.g. "Workflow.Admin".
/// </summary>
public sealed class UserRole
{
    private UserRole()
    {
    }

    public string UserId { get; private set; } = string.Empty;

    public string RoleId { get; private set; } = string.Empty;

    public DateTimeOffset GrantedAtUtc { get; private set; }

    public static UserRole Create(string userId, string roleId, DateTimeOffset grantedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleId);

        return new UserRole
        {
            UserId = userId.Trim(),
            RoleId = roleId.Trim(),
            GrantedAtUtc = grantedAtUtc,
        };
    }
    /// <summary>
    /// Rebuilds a role grant from persisted state.
    /// </summary>
    public static UserRole Restore(string userId, string roleId, DateTimeOffset grantedAtUtc) =>
        new()
        {
            UserId = userId,
            RoleId = roleId,
            GrantedAtUtc = grantedAtUtc,
        };
}
