using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Reads the identity of the callers and keeps it in step with the identity provider.
/// </summary>
/// <remarks>
/// The port is the reading of the identity and the writing of what the provider says
/// about the caller. The two halves are the ports of their own —
/// <see cref="IIdentityReader"/> and <see cref="IIdentityWriter"/> — and this port is
/// both of them, which is why the caller that reads the identity of a caller and the
/// provider that writes it may share one implementation. The administration of the
/// tenant has a port of its own for each of its concerns.
/// </remarks>
public interface IUserGroupRepository : IIdentityReader, IIdentityWriter, IGroupPageReader
{
    /// <summary>
    /// Every group of the tenant. The list is not bounded, because the parent chain of a
    /// group is walked through it.
    /// </summary>
    Task<IReadOnlyList<Group>> ListGroupsAsync(string tenantId, CancellationToken cancellationToken);

    Task<IReadOnlyList<GroupMember>> ListMembershipsAsync(string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the user's group memberships within one tenant, including every ancestor
    /// group. The tenant is part of the question: the same group id may exist in another
    /// tenant, and that group is not a membership of this one.
    /// </summary>
    Task<IReadOnlySet<string>> GetEffectiveGroupMembershipsAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken);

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
}
