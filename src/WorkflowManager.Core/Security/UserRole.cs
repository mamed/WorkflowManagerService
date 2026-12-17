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
}
