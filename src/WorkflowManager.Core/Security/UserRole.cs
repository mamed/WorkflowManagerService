namespace WorkflowManager.Core.Security;

/// <summary>
/// Links a user to a platform role, e.g. "Workflow.Admin".
/// </summary>
/// <remarks>
/// The grant belongs to a tenant: the same user id and the same role id may exist in
/// more than one tenant, and a role granted in one of them says nothing about the other.
/// </remarks>
public sealed class UserRole
{
    private UserRole()
    {
    }

    public string TenantId { get; private set; } = string.Empty;

    public string UserId { get; private set; } = string.Empty;

    public string RoleId { get; private set; } = string.Empty;

    public DateTimeOffset GrantedAtUtc { get; private set; }

    public static UserRole Create(string tenantId, string userId, string roleId, DateTimeOffset grantedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleId);

        return new UserRole
        {
            TenantId = tenantId.Trim(),
            UserId = userId.Trim(),
            RoleId = roleId.Trim(),
            GrantedAtUtc = grantedAtUtc,
        };
    }
    /// <summary>
    /// Rebuilds a role grant from persisted state.
    /// </summary>
    public static UserRole Restore(string tenantId, string userId, string roleId, DateTimeOffset grantedAtUtc) =>
        new()
        {
            TenantId = tenantId,
            UserId = userId,
            RoleId = roleId,
            GrantedAtUtc = grantedAtUtc,
        };
}
