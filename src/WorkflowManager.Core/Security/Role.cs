namespace WorkflowManager.Core.Security;

/// <summary>
/// A platform-wide role that users can hold, e.g. "Workflow.Admin".
/// </summary>
public sealed class Role
{
    private Role()
    {
    }

    public string RoleId { get; private set; } = string.Empty;

    public string TenantId { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public static Role Create(string roleId, string tenantId, string name, string? description = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new Role
        {
            RoleId = roleId.Trim(),
            TenantId = tenantId.Trim(),
            Name = name.Trim(),
            Description = description?.Trim() ?? string.Empty,
        };
    }
}
