using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads the identity of the callers and keeps it in step with the identity provider.
/// </summary>
/// <remarks>
/// The store is the store of the reads of the evaluation and of the writes of the
/// provider, and the rows of the identity itself are shared with the stores of the
/// administration through <see cref="IdentityStore"/>. The store is sealed: a port is
/// implemented by composition and not by inheriting this one.
/// </remarks>
public sealed class UserGroupRepository(WorkflowManagerDbContext context) : IUserGroupRepository
{
    private readonly IdentityStore _identity = new(context);

    public Task<User?> GetUserAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken) =>
        _identity.GetUserAsync(tenantId, userId, cancellationToken);

    public Task<IReadOnlyList<User>> ListUsersAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken) =>
        _identity.ListUsersAsync(tenantId, userIds, cancellationToken);

    public Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken) =>
        _identity.ListUserRolesAsync(tenantId, userIds, cancellationToken);

    public Task SaveUserAsync(User user, CancellationToken cancellationToken) =>
        _identity.SaveUserAsync(user, cancellationToken);

    public Task SaveGroupAsync(Group group, CancellationToken cancellationToken) =>
        _identity.SaveGroupAsync(group, cancellationToken);

    public Task ReplaceUserRolesAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> roleIds,
        DateTimeOffset grantedAtUtc,
        CancellationToken cancellationToken) =>
        _identity.ReplaceUserRolesAsync(
            tenantId,
            userId,
            roleIds,
            grantedAtUtc,
            cancellationToken);

    public Task<IReadOnlyList<Group>> ListGroupsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken) =>
        _identity.ListGroupsPageAsync(tenantId, page, cancellationToken);

    public Task<int> CountGroupsAsync(string tenantId, CancellationToken cancellationToken) =>
        _identity.CountGroupsAsync(tenantId, cancellationToken);

    public async Task<IReadOnlyList<Group>> ListGroupsAsync(
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entities = await context.Groups
            .AsNoTracking()
            .Where(group => group.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlyList<GroupMember>> ListMembershipsAsync(
        string tenantId,
        CancellationToken cancellationToken)
    {
        // A membership carries the tenant of its group: the one of another tenant is not
        // read here.
        var entities = await context.GroupMembers
            .AsNoTracking()
            .Where(membership => membership.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlySet<string>> GetEffectiveGroupMembershipsAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        // Only the groups of the tenant are loaded: the parent chain of a group of another
        // tenant must not be walked, and a group id may exist in more than one tenant.
        var groups = await context.Groups
            .AsNoTracking()
            .Where(group => group.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var memberships = await context.GroupMembers
            .AsNoTracking()
            .Where(membership => membership.TenantId == tenantId && membership.UserId == userId)
            .ToListAsync(cancellationToken);

        return GroupMembershipResolver.Expand(
            groups.Select(entity => entity.ToDomain()),
            memberships.Select(entity => entity.ToDomain()),
            userId,
            tenantId);
    }

    public async Task SaveGroupMemberAsync(GroupMember membership, CancellationToken cancellationToken)
    {
        // The tracked row comes first: a membership that was added in this unit of work
        // is not in the database yet.
        var exists = context.GroupMembers.Local.Any(
                stored => stored.TenantId == membership.TenantId &&
                    stored.GroupId == membership.GroupId &&
                    stored.UserId == membership.UserId)
            || await context.GroupMembers
                .AnyAsync(
                    stored => stored.TenantId == membership.TenantId &&
                        stored.GroupId == membership.GroupId &&
                        stored.UserId == membership.UserId,
                    cancellationToken);

        if (!exists)
        {
            context.GroupMembers.Add(membership.ToEntity());
        }
    }

    public async Task ReplaceUserMembershipsAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> groupIds,
        DateTimeOffset joinedAtUtc,
        CancellationToken cancellationToken)
    {
        var wanted = new HashSet<string>(groupIds, StringComparer.Ordinal);

        // Only the memberships of the tenant are read: the ones of another tenant are not
        // the caller's business and stay as they are.
        var stored = await context.GroupMembers
            .Where(membership => membership.TenantId == tenantId && membership.UserId == userId)
            .ToListAsync(cancellationToken);

        // The rows that were added in this unit of work are not in the database yet: they
        // are part of the list, so they are pruned with it.
        stored.AddRange(context.GroupMembers.Local
            .Where(membership =>
                string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
                string.Equals(membership.UserId, userId, StringComparison.Ordinal)));

        foreach (var membership in stored)
        {
            if (!wanted.Contains(membership.GroupId))
            {
                // The user was taken out of the group: the membership goes away.
                context.GroupMembers.Remove(membership);
            }
        }

        foreach (var groupId in wanted)
        {
            if (!stored.Any(membership =>
                    string.Equals(membership.GroupId, groupId, StringComparison.Ordinal) &&
                    string.Equals(membership.UserId, userId, StringComparison.Ordinal)))
            {
                context.GroupMembers.Add(
                    GroupMember.Create(tenantId, groupId, userId, joinedAtUtc).ToEntity());
            }
        }
    }
}
