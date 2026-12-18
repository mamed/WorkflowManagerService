using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores users, groups and their memberships, and resolves the data a permission
/// evaluation needs.
/// </summary>
public interface IUserGroupRepository
{
    Task<User?> GetUserAsync(string userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Group>> ListGroupsAsync(string tenantId, CancellationToken cancellationToken);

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
