namespace WorkflowManager.Core.Security;

/// <summary>
/// One role the platform knows, as the administration sees it.
/// </summary>
/// <param name="Name">The name of the role.</param>
/// <param name="Permissions">The permissions the role holds.</param>
/// <param name="System">Whether the role is one of the platform's own.</param>
public sealed record SystemRoleView(string Name, IReadOnlyList<string> Permissions, bool System);

/// <summary>
/// The roles the platform knows, and the permissions each of them holds.
/// </summary>
/// <remarks>
/// The roles are the gates of the surfaces of the platform, and the fine-grained rights
/// of a caller live in the permissions of the deny-overrides. A role that is not a system
/// role is one the tenant writes for itself, and the platform does not know its rights
/// until the tenant grants them.
/// <para>
/// The permissions of a role are **derived** from the catalogue of the platform and from
/// the one list of the privileges of the deployment: a list written by hand is a copy of
/// the catalogue, and a copy drifts. The administrator of a tenant holds every permission
/// of the tenant and not the privileges of the deployment — the dashboard of the
/// scheduler and the sweep of the OCR cross the tenants of the platform.
/// </para>
/// </remarks>
public static class SystemRoles
{
    /// <summary>The permissions the administrator of a tenant holds.</summary>
    public static IReadOnlyList<string> AdministratorPermissions { get; } =
        RoleName.TenantPermissions
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// The permissions the operator of the platform holds: the privileges of the
    /// deployment, and nothing else.
    /// </summary>
    public static IReadOnlyList<string> PlatformOperatorPermissions { get; } =
        RoleName.DeploymentPrivileges
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

    /// <summary>The roles the platform knows.</summary>
    public static IReadOnlyList<SystemRoleView> All { get; } =
    [
        new SystemRoleView(RoleName.Administrator, AdministratorPermissions, true),
        new SystemRoleView(RoleName.PlatformOperator, PlatformOperatorPermissions, true),
    ];
}
