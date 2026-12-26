using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads the identity of the callers and keeps it in step with the identity provider.
/// </summary>
/// <remarks>
/// The store of the identity is the store of the reads of the evaluation and of the
/// writes of the provider. The store of the administration is a store of its own:
/// <see cref="AdminUserGroupRepository"/>.
/// </remarks>
public sealed class UserGroupRepository(WorkflowManagerDbContext context) : IUserGroupRepository
{
    public Task<User?> GetUserAsync(string tenantId, string userId, CancellationToken cancellationToken) =>
        IdentityStore.GetUserAsync(context, tenantId, userId, cancellationToken);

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

    public Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken) =>
        IdentityStore.ListUserRolesAsync(context, tenantId, userId, cancellationToken);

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

    public Task SaveUserAsync(User user, CancellationToken cancellationToken) =>
        IdentityStore.SaveUserAsync(context, user, cancellationToken);

    public Task SaveGroupAsync(Group group, CancellationToken cancellationToken) =>
        IdentityStore.SaveGroupAsync(context, group, cancellationToken);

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

    public Task ReplaceUserRolesAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> roleIds,
        DateTimeOffset grantedAtUtc,
        CancellationToken cancellationToken) =>
        IdentityStore.ReplaceUserRolesAsync(
            context,
            tenantId,
            userId,
            roleIds,
            grantedAtUtc,
            cancellationToken);
}
