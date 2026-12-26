using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores users, groups and their memberships, and resolves the data a permission
/// evaluation needs.
/// </summary>
public interface IUserGroupRepository
{
    /// <summary>
    /// One user of one tenant. The tenant is part of the question: the same user id may
    /// exist in more than one tenant, and the user of another tenant is not this one.
    /// </summary>
    Task<User?> GetUserAsync(string tenantId, string userId, CancellationToken cancellationToken);

    /// <summary>
    /// Every group of the tenant. The list is not bounded, because the parent chain of a
    /// group is walked through it.
    /// </summary>
    Task<IReadOnlyList<Group>> ListGroupsAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the groups of the tenant, for the callers that show them.
    /// </summary>
    Task<IReadOnlyList<Group>> ListGroupsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many groups the tenant has, so a caller knows how many pages there are.
    /// </summary>
    Task<int> CountGroupsAsync(string tenantId, CancellationToken cancellationToken);

    Task<IReadOnlyList<GroupMember>> ListMembershipsAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// The roles of a user within one tenant. A role granted in another tenant says
    /// nothing about this one.
    /// </summary>
    Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the user's group memberships within one tenant, including every ancestor
    /// group. The tenant is part of the question: the same group id may exist in another
    /// tenant, and that group is not a membership of this one.
    /// </summary>
    Task<IReadOnlySet<string>> GetEffectiveGroupMembershipsAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Every user of the tenant, for the administration that lists the users and the
    /// groups in one list.
    /// </summary>
    Task<IReadOnlyList<User>> ListUsersAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// The roles of several users of one tenant, in one read. A role granted in another
    /// tenant says nothing about this one.
    /// </summary>
    Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// The members of several groups of one tenant, in one read.
    /// </summary>
    Task<IReadOnlyList<GroupMember>> ListGroupMembersAsync(
        string tenantId,
        IReadOnlyCollection<string> groupIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// One page of the users of the tenant, for the administration that lists them.
    /// </summary>
    Task<IReadOnlyList<User>> ListUsersPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>
    /// How many users the tenant has, so a caller knows how many pages there are.
    /// </summary>
    Task<int> CountUsersAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// One group of the tenant, or null when the tenant has no group of that id. The
    /// tenant is part of the question: the same group id may exist in another tenant.
    /// </summary>
    Task<Group?> GetGroupAsync(string tenantId, string groupId, CancellationToken cancellationToken);

    /// <summary>
    /// The members of one group of the tenant.
    /// </summary>
    Task<IReadOnlyList<string>> ListGroupMembersAsync(
        string tenantId,
        string groupId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Enables or disables a user of the tenant. A user is disabled and not deleted: the
    /// trail of the tenant names the user, and a deleted user would break it.
    /// </summary>
    Task SetUserEnabledAsync(
        string tenantId,
        string userId,
        bool enabled,
        CancellationToken cancellationToken);

    /// <summary>
    /// Removes a group of the tenant and its memberships.
    /// </summary>
    Task RemoveGroupAsync(string tenantId, string groupId, CancellationToken cancellationToken);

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

    Task SaveUserAsync(User user, CancellationToken cancellationToken);

    Task SaveGroupAsync(Group group, CancellationToken cancellationToken);

    Task SaveGroupMemberAsync(GroupMember membership, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the group memberships of a user within one tenant: the memberships that
    /// are not in the list are taken away, and the ones that are in it are written.
    /// </summary>
    /// <remarks>
    /// The list is the truth of the identity provider, so a group the user was taken out
    /// of must not stay in the platform. The tenant is part of the question: a membership
    /// of a group of another tenant is not a membership of this one.
    /// </remarks>
    Task ReplaceUserMembershipsAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> groupIds,
        DateTimeOffset joinedAtUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the roles of a user within one tenant: the roles that are not in the list
    /// are taken away, and the ones that are in it are written.
    /// </summary>
    /// <remarks>
    /// The tenant is part of the question: the roles of a user of another tenant are not
    /// this one's to take away.
    /// </remarks>
    Task ReplaceUserRolesAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> roleIds,
        DateTimeOffset grantedAtUtc,
        CancellationToken cancellationToken);
}
