namespace WorkflowManager.Core.Security;

/// <summary>
/// The names of the roles a caller of the platform can hold.
/// </summary>
/// <remarks>
/// The names are defined here, in the domain, and once more in the contract of the
/// clients. The values have to stay identical: a client stores the value of the contract
/// in its access control entries, and the platform compares those entries with the value
/// of the domain. A test pins the two lists to each other.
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
    /// The privileges of the deployment: they are not the rights of the administrator of
    /// a tenant, because they cross the tenants of the platform.
    /// </summary>
    public static IReadOnlySet<string> DeploymentPrivileges { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            PermissionKey.WorkflowJobManage.Value,
            PermissionKey.WorkflowCorrespondenceOcrSweep.Value,
        };
}
