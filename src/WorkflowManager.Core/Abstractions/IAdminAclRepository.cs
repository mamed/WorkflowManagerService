using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The outcome of the removal of one entry of the list of the tenant.
/// </summary>
public enum AclEntryRemoval
{
    /// <summary>The entry was in the list of the tenant, and it is gone.</summary>
    Removed = 0,

    /// <summary>There is no entry of that id: in any list, or in none.</summary>
    NotFound = 1,

    /// <summary>
    /// The entry is there, and it belongs to another list: a list of a resource, with its
    /// own rule of inheritance. The list editor of that resource owns it.
    /// </summary>
    ForeignList = 2,
}

/// <summary>
/// One entry of the list of the tenant, with the identity of the list it belongs to.
/// </summary>
/// <param name="Entry">The rule itself.</param>
/// <param name="AclId">The id of the list the rule belongs to.</param>
/// <param name="Scope">The scope of the list the rule belongs to.</param>
/// <param name="Inheritance">Whether the list inherits from its parent.</param>
public sealed record TenantAclEntry(
    AccessControlEntry Entry,
    Guid AclId,
    ResourceScope Scope,
    InheritanceMode Inheritance);

/// <summary>
/// The permissions of the deny-overrides of a tenant, one rule at a time.
/// </summary>
/// <remarks>
/// The port addresses **the list of the tenant** and nothing else: the list of a
/// resource is published and edited as a whole by the editor of that resource, and the
/// administration of the tenant does not reach it. A rule that belongs to another list is
/// refused, and not taken away behind the back of the editor that owns it.
/// </remarks>
public interface IAdminAclRepository
{
    /// <summary>
    /// One page of the rules of the list of the tenant.
    /// </summary>
    Task<IReadOnlyList<TenantAclEntry>> ListTenantEntriesAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many rules the list of the tenant holds, so a caller knows how many pages
    /// there are.
    /// </summary>
    Task<int> CountTenantEntriesAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// Adds one rule to the list of the tenant, and creates that list when the tenant
    /// has none. The rule is returned with the id it was written under.
    /// </summary>
    Task<TenantAclEntry> AddTenantEntryAsync(
        string tenantId,
        AccessControlEntry entry,
        CancellationToken cancellationToken);

    /// <summary>
    /// Takes one rule out of the list of the tenant. It answers what happened: a rule of
    /// another list is not the caller's to take away.
    /// </summary>
    Task<AclEntryRemoval> RemoveTenantEntryAsync(
        string tenantId,
        Guid entryId,
        CancellationToken cancellationToken);
}
