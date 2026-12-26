using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// One role a caller of the platform can hold.
/// </summary>
public sealed record AdminRoleView(string Name, IReadOnlyList<string> Permissions, bool System);

/// <summary>
/// The roles the platform knows, and the permissions each of them gates.
/// </summary>
/// <remarks>
/// The roles are the gates of the surfaces of the platform, and the fine-grained rights
/// of a caller live in the permissions of the deny-overrides. A role that is not a system
/// role is one the tenant writes for itself, and the platform does not know its rights
/// until the tenant grants them.
/// <para>
/// The permissions of a role are **derived** from the catalogue of the platform and are
/// not written out a second time: a list written by hand is a copy of the catalogue, and
/// a copy drifts. The administrator of a tenant holds every permission of the tenant and
/// not the privileges of the deployment — the dashboard of the scheduler and the sweep of
/// the OCR cross the tenants of the platform.
/// </para>
/// </remarks>
public static class SystemRoles
{
    /// <summary>The permissions the administrator of a tenant holds.</summary>
    public static IReadOnlyList<string> AdministratorPermissions { get; } =
        PermissionKey.All
            .Select(key => key.Value)
            .Where(value => !RoleName.DeploymentPrivileges.Contains(value))
            .ToArray();

    /// <summary>
    /// The permissions the operator of the platform holds: the dashboard of the scheduler
    /// and the trail of the tenant.
    /// </summary>
    public static IReadOnlyList<string> PlatformOperatorPermissions { get; } =
    [
        PermissionKey.WorkflowJobManage.Value,
        PermissionKey.WorkflowAuditRead.Value,
    ];

    /// <summary>The roles the platform knows.</summary>
    public static IReadOnlyList<AdminRoleView> All { get; } =
    [
        new AdminRoleView(RoleName.Administrator, AdministratorPermissions, true),
        new AdminRoleView(RoleName.PlatformOperator, PlatformOperatorPermissions, true),
    ];
}
