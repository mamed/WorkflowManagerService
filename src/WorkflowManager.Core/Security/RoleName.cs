namespace WorkflowManager.Core.Security;

/// <summary>
/// The names of the roles a caller of the platform can hold, the catalogue of the roles,
/// and the permissions each of them holds.
/// </summary>
/// <remarks>
/// The names are defined here, in the domain, and once more in the contract of the
/// clients. The values have to stay identical: a client stores the value of the contract
/// in its access control entries, and the platform compares those entries with the value
/// of the domain. A test pins the two lists to each other.
/// <para>
/// The vocabulary and the policy of the roles live here together, and not in two
/// assemblies: the evaluation of a permission is in the domain, and it needs the
/// derivation, so the derivation is in the domain too.
/// <para>
/// The comparison of the names is **ordinal** everywhere: the names are written down,
/// and a name that is not one of them is a name the platform does not know. A grant of
/// a name in another casing is refused at the boundary, and a role that a provider
/// brought in another casing is a role the tenant wrote for itself — its entries fire
/// as the tenant wrote them.
/// </para>
/// </remarks>
public static class RoleName
{
    /// <summary>The administrator of a tenant.</summary>
    public const string Administrator = "Workflow.Admin";

    /// <summary>
    /// The operator of the platform: a privilege of the deployment and not of a tenant.
    /// </summary>
    public const string PlatformOperator = "Workflow.Platform.Operator";

    /// <summary>
    /// The name of the administrator that the frozen baseline names (D13). It resolves to
    /// the role of the administrator: the identity provider may write either of them.
    /// </summary>
    public const string BaselineAdministrator = "Administrator";

    /// <summary>
    /// The name of the operator of the platform that the frozen baseline names (D13). It
    /// resolves to the role of the operator of the platform.
    /// </summary>
    public const string BaselinePlatformOperator = "PlatformOperator";

    /// <summary>
    /// The privileges of the deployment: they cross the tenants of the platform, so they
    /// are not the rights of the administrator of a tenant.
    /// </summary>
    /// <remarks>
    /// There is one list of them, and the two roles are derived from it: the operator of
    /// the platform holds them, and the administrator of a tenant holds every permission
    /// of the platform but these. Two lists that disagree would say that a privilege is
    /// held by nobody, or by both.
    /// </remarks>
    public static IReadOnlySet<string> DeploymentPrivileges { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            PermissionKey.WorkflowJobManage.Value,
            PermissionKey.WorkflowCorrespondenceOcrSweep.Value,
        };

    /// <summary>
    /// The permissions of a tenant: every permission of the platform but the privileges
    /// of the deployment.
    /// </summary>
    public static IReadOnlySet<string> TenantPermissions { get; } =
        new HashSet<string>(
            PermissionKey.All
                .Select(key => key.Value)
                .Where(value => !DeploymentPrivileges.Contains(value)),
            StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The catalogue of the roles: every name a token may carry and a tenant may grant.
    /// </summary>
    /// <remarks>
    /// It is the one catalogue: the policy of the door, the grant validation and the
    /// route that publishes the roles all read it. The scopes of the door are **not**
    /// roles — they open a door and they are not grantable — and they live in a class of
    /// their own: <see cref="AdminScope"/>.
    /// </remarks>
    public static IReadOnlyList<SystemRoleView> All { get; } =
    [
        new SystemRoleView(
            Administrator,
            TenantPermissions.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
            System: true),
        new SystemRoleView(
            BaselineAdministrator,
            TenantPermissions.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
            System: true),
        new SystemRoleView(
            PlatformOperator,
            DeploymentPrivileges.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
            System: true),
        new SystemRoleView(
            BaselinePlatformOperator,
            DeploymentPrivileges.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
            System: true),
    ];

    /// <summary>
    /// The names that resolve to a role: the names of the catalogue.
    /// </summary>
    public static IReadOnlySet<string> Names { get; } =
        All.Select(role => role.Name).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The permissions the role holds.
    /// </summary>
    /// <param name="roleName">The name of the role.</param>
    /// <remarks>
    /// A role the platform does not know derives nothing: the tenant writes it for
    /// itself, and the platform does not know its rights until the tenant grants them
    /// one by one.
    /// </remarks>
    public static IReadOnlySet<string> PermissionsOf(string roleName) =>
        Resolve(roleName)?.Permissions.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? UnknownRole;

    /// <summary>
    /// Whether the platform knows the role, and therefore derives its permissions.
    /// </summary>
    public static bool IsKnown(string roleName) => Resolve(roleName) is not null;

    /// <summary>
    /// The role the name resolves to.
    /// </summary>
    private static SystemRoleView? Resolve(string roleName) =>
        All.FirstOrDefault(role =>
            string.Equals(role.Name, roleName, StringComparison.Ordinal));

    /// <summary>The permissions of a role the platform does not know: none of them.</summary>
    private static readonly IReadOnlySet<string> UnknownRole =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
