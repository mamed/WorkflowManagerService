using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// A page of the groups of a tenant, and how many groups the tenant holds.
/// </summary>
/// <remarks>
/// The page of the groups is a read of the identity and not a read of the
/// administration: the console of the platform lists the groups of the tenant, and the
/// administration of the tenant lists them too. The read belongs to the identity, and
/// the ports that need it take it from here — the identity itself
/// (<see cref="IUserGroupRepository"/>) and the administration of the records
/// (<see cref="IAdminSubjectRepository"/>).
/// </remarks>
public interface IGroupPageReader
{
    /// <summary>One page of the groups of the tenant, by name and by id.</summary>
    Task<IReadOnlyList<Group>> ListGroupsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>How many groups the tenant holds.</summary>
    Task<int> CountGroupsAsync(string tenantId, CancellationToken cancellationToken);
}
