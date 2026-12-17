using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores access control lists and resolves the scope chain that applies to a resource.
/// </summary>
public interface IAclRepository
{
    Task<AccessControlList?> GetAsync(Guid aclId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the lists that apply to a resource, ordered most specific first (the
    /// resource's own scope, then its parents).
    /// </summary>
    Task<IReadOnlyList<AccessControlList>> GetScopeChainAsync(
        ResourceScope scope,
        string resourceType,
        string resourceId,
        string tenantId,
        CancellationToken cancellationToken);

    Task SaveAsync(AccessControlList acl, CancellationToken cancellationToken);
}
