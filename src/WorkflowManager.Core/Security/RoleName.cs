namespace WorkflowManager.Core.Security;

/// <summary>
/// The names of the roles a caller of the platform can hold, and the permissions each of
/// them derives.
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
    /// The name of the administrator that the frozen baseline names (D13). It is an alias
    /// of <see cref="Administrator"/>: the identity provider may write either of them.
    /// </summary>
    public const string BaselineAdministrator = "Administrator";

    /// <summary>
    /// The name of the operator of the platform that the frozen baseline names (D13). It
    /// is an alias of <see cref="PlatformOperator"/>.
    /// </summary>
    public const string BaselinePlatformOperator = "PlatformOperator";

    /// <summary>
    /// The scope that opens the administration of a tenant (D13). It is an alias of
    /// <see cref="Administrator"/>: it opens the same door.
    /// </summary>
    public const string BaselineAdminScope = "workflow.admin";

    /// <summary>
    /// The scope that opens the privilege of the deployment (D13). It is an alias of
    /// <see cref="PlatformOperator"/>.
    /// </summary>
    public const string BaselinePlatformAdminScope = "workflow.platform.admin";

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
    /// The permissions the role holds.
    /// </summary>
    /// <param name="roleName">The name of the role.</param>
    /// <remarks>
    /// A role the platform does not know derives nothing: the tenant writes it for
    /// itself, and the platform does not know its rights until the tenant grants them
    /// one by one.
    /// </remarks>
    public static IReadOnlySet<string> PermissionsOf(string roleName) => roleName switch
    {
        Administrator or BaselineAdministrator or BaselineAdminScope => TenantPermissions,
        PlatformOperator or BaselinePlatformOperator or BaselinePlatformAdminScope => DeploymentPrivileges,
        _ => UnknownRole,
    };

    /// <summary>
    /// Whether the platform knows the role, and therefore derives its permissions.
    /// </summary>
    public static bool IsKnown(string roleName) =>
        string.Equals(roleName, Administrator, StringComparison.OrdinalIgnoreCase)
        || string.Equals(roleName, PlatformOperator, StringComparison.OrdinalIgnoreCase)
        || string.Equals(roleName, BaselineAdministrator, StringComparison.OrdinalIgnoreCase)
        || string.Equals(roleName, BaselinePlatformOperator, StringComparison.OrdinalIgnoreCase)
        || string.Equals(roleName, BaselineAdminScope, StringComparison.OrdinalIgnoreCase)
        || string.Equals(roleName, BaselinePlatformAdminScope, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Every name the platform answers to when it is asked which roles it knows: the two
    /// roles of the domain and the four names of the baseline that are aliases of them.
    /// </summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Administrator,
        PlatformOperator,
        BaselineAdministrator,
        BaselinePlatformOperator,
        BaselineAdminScope,
        BaselinePlatformAdminScope,
    ];

    /// <summary>The permissions of a role the platform does not know: none of them.</summary>
    private static readonly IReadOnlySet<string> UnknownRole =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
