using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores users, groups and their memberships, and resolves the data a permission
/// evaluation needs.
/// </summary>
public interface IUserGroupRepository
{
    Task<User?> GetUserAsync(string userId, CancellationToken cancellationToken);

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

    Task<IReadOnlyList<UserRole>> ListUserRolesAsync(string userId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the user's group memberships within one tenant, including every ancestor
    /// group. The tenant is part of the question: the same group id may exist in another
    /// tenant, and that group is not a membership of this one.
    /// </summary>
    Task<IReadOnlySet<string>> GetEffectiveGroupMembershipsAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken);

    Task SaveUserAsync(User user, CancellationToken cancellationToken);

    Task SaveGroupAsync(Group group, CancellationToken cancellationToken);

    Task SaveGroupMemberAsync(GroupMember membership, CancellationToken cancellationToken);
}
