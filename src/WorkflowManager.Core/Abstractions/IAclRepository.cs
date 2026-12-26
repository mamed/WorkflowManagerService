using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores access control lists and resolves the scope chain that applies to a resource.
/// </summary>
/// <remarks>
/// The port is the reading of the chain and the publishing of a list. The administration
/// of the permissions of a tenant writes the entries of the list of the tenant one by
/// one, and that is a port of its own: <see cref="IAdminAclRepository"/>.
/// </remarks>
public interface IAclRepository
{
    Task<AccessControlList?> GetAsync(Guid aclId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the list of one scope, if there is one: a resource has one list per scope.
    /// </summary>
    Task<AccessControlList?> GetByScopeAsync(
        string resourceType,
        string resourceId,
        ResourceScope scope,
        string tenantId,
        CancellationToken cancellationToken);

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
