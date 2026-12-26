using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The records of the administration of a tenant, read one page at a time.
/// </summary>
/// <remarks>
/// The port is the reading of the records: the users and the groups of the tenant, and
/// the page of them that the administration shows. The writes have a port of their own
/// — <see cref="IAdminRecordRepository"/> — and the grants have one too:
/// <see cref="IAdminGrantRepository"/>.
/// </remarks>
public interface IAdminSubjectRepository : IIdentityReader
{
    /// <summary>One group of the tenant, or null when the tenant has no group of that id.</summary>
    Task<Group?> GetGroupAsync(string tenantId, string groupId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the users and of the groups of the tenant, in one order: the users
    /// first, then the groups, and inside each of them by name and by id.
    /// </summary>
    /// <remarks>
    /// The page is cut by the store and not by the application: a tenant with many users
    /// and many groups must not load all of them to draw its first page.
    /// </remarks>
    Task<IReadOnlyList<SubjectRecord>> ListSubjectsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>How many records the administration of the tenant holds.</summary>
    Task<int> CountSubjectsAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>One page of the users of the tenant.</summary>
    Task<IReadOnlyList<User>> ListUsersPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>How many users the tenant has.</summary>
    Task<int> CountUsersAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>One page of the groups of the tenant.</summary>
    Task<IReadOnlyList<Group>> ListGroupsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>How many groups the tenant has.</summary>
    Task<int> CountGroupsAsync(string tenantId, CancellationToken cancellationToken);
}
