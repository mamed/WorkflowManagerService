using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The users and the groups of a tenant, as the administration of the tenant changes them.
/// </summary>
/// <remarks>
/// The port is the administration: it creates the records, changes their roles, their
/// members, their name and their state, and it reads them one page at a time. The
/// reading of the identity of a caller is a port of its own:
/// <see cref="IUserGroupRepository"/>.
/// </remarks>
public interface IAdminUserGroupRepository
{
    /// <summary>One user of the tenant, or null when the tenant has no user of that id.</summary>
    Task<User?> GetUserAsync(string tenantId, string userId, CancellationToken cancellationToken);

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

    /// <summary>The roles of one user of the tenant.</summary>
    Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken);

    /// <summary>The roles of several users of one tenant, in one read.</summary>
    Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken);

    /// <summary>The members of one group of the tenant: the ids of the users of it.</summary>
    Task<IReadOnlyList<string>> ListGroupMembersAsync(
        string tenantId,
        string groupId,
        CancellationToken cancellationToken);

    /// <summary>The members of several groups of one tenant, in one read.</summary>
    Task<IReadOnlyList<GroupMember>> ListGroupMembersAsync(
        string tenantId,
        IReadOnlyCollection<string> groupIds,
        CancellationToken cancellationToken);

    Task SaveUserAsync(User user, CancellationToken cancellationToken);

    Task SaveGroupAsync(Group group, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the roles of a user within one tenant: the roles that are not in the list
    /// are taken away, and the ones that are in it are written.
    /// </summary>
    Task ReplaceUserRolesAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> roleIds,
        DateTimeOffset grantedAtUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the members of one group of the tenant: the members that are not in the
    /// list are taken away, and the ones that are in it are written.
    /// </summary>
    Task ReplaceGroupMembersAsync(
        string tenantId,
        string groupId,
        IReadOnlyCollection<string> userIds,
        DateTimeOffset joinedAtUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes the name and the state of a user, and grows its version — but only when the
    /// row is at the version the caller sent. It answers whether the row was written: a
    /// write of zero rows is a precondition that was not met and not a change.
    /// </summary>
    Task<bool> TryUpdateUserAsync(
        string tenantId,
        string userId,
        int expectedVersion,
        string displayName,
        bool isActive,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes the name of a group, and grows its version — but only when the row is at
    /// the version the caller sent.
    /// </summary>
    Task<bool> TryUpdateGroupAsync(
        string tenantId,
        string groupId,
        int expectedVersion,
        string name,
        CancellationToken cancellationToken);

    /// <summary>
    /// Disables a user and grows its version. A user is disabled and not deleted: the
    /// trail of the tenant names the user, and a deleted user would break it.
    /// </summary>
    Task DisableUserAsync(string tenantId, string userId, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a group of the tenant, its memberships, and the rules that name it: a
    /// rule that names a group that is not there is a rule that never fires and that the
    /// administration believes in.
    /// </summary>
    Task RemoveGroupAsync(string tenantId, string groupId, CancellationToken cancellationToken);
}
