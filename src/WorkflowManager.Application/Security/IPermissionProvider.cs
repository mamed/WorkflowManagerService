using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Implemented by an upper domain system to register its own permission keys, for example
/// "Task.Assign" or "Board.Configure". The platform never needs to know them in advance.
/// </summary>
public interface IPermissionProvider
{
    IReadOnlyCollection<PermissionKey> GetPermissions();
}
