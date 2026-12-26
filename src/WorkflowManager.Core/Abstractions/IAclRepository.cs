using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores access control lists and resolves the scope chain that applies to a resource.
/// </summary>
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

    /// <summary>
    /// One page of the entries of the tenant, for the administration that edits the
    /// permissions of the deny-overrides.
    /// </summary>
    Task<IReadOnlyList<AccessControlEntry>> ListEntriesAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many entries the tenant has, so a caller knows how many pages there are.
    /// </summary>
    Task<int> CountEntriesAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// Adds one entry to the list of the tenant, and creates that list when the tenant
    /// has none. The entry is returned with the id it was written under.
    /// </summary>
    Task<AccessControlEntry> AddTenantEntryAsync(
        string tenantId,
        AccessControlEntry entry,
        CancellationToken cancellationToken);

    /// <summary>
    /// Removes one entry of the tenant. It answers whether the entry was there: an entry
    /// of another tenant is not the caller's to remove.
    /// </summary>
    Task<bool> RemoveEntryAsync(Guid entryId, string tenantId, CancellationToken cancellationToken);
}
