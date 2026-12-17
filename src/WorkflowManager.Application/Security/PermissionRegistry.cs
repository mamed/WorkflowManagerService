using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// The set of permissions the platform knows about: the built-in workflow permissions plus
/// whatever the registered <see cref="IPermissionProvider"/> instances contribute.
/// </summary>
public sealed class PermissionRegistry
{
    private readonly IReadOnlySet<string> _known;

    public PermissionRegistry(IEnumerable<IPermissionProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);

        var keys = new List<PermissionKey>
        {
            PermissionKey.WorkflowDefinitionRead,
            PermissionKey.WorkflowDefinitionWrite,
            PermissionKey.WorkflowInstanceStart,
            PermissionKey.WorkflowInstanceRead,
            PermissionKey.WorkflowInstanceAdvance,
            PermissionKey.WorkflowInstanceCancel,
            PermissionKey.WorkflowApprovalRequest,
            PermissionKey.WorkflowApprovalDecide,
            PermissionKey.WorkflowAclManage,
            PermissionKey.WorkflowJobManage,
            PermissionKey.WorkflowAuditRead,
        };

        foreach (var provider in providers)
        {
            keys.AddRange(provider.GetPermissions());
        }

        AllPermissions = keys;
        _known = new HashSet<string>(
            keys.Select(key => key.Value),
            StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyCollection<PermissionKey> AllPermissions { get; }

    /// <summary>
    /// Whether the permission is one the platform or a registered provider knows about.
    /// </summary>
    public bool IsKnown(PermissionKey permissionKey)
    {
        ArgumentNullException.ThrowIfNull(permissionKey);
        return _known.Contains(permissionKey.Value);
    }
}
