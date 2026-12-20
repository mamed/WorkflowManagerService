using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

public sealed class UserGroupRepository(WorkflowManagerDbContext context) : IUserGroupRepository
{
    public async Task<User?> GetUserAsync(string tenantId, string userId, CancellationToken cancellationToken)
    {
        // The tenant is part of the key: the user of another tenant is not this one.
        var entity = await context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(
                user => user.TenantId == tenantId && user.UserId == userId,
                cancellationToken);

        return entity?.ToDomain();
    }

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

    public async Task<IReadOnlyList<Group>> ListGroupsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The page is read from the store: the console of a tenant with many groups does
        // not need every one of them to draw the first page of the tree.
        var entities = await context.Groups
            .AsNoTracking()
            .Where(group => group.TenantId == tenantId)
            .OrderBy(group => group.Name)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public Task<int> CountGroupsAsync(string tenantId, CancellationToken cancellationToken) =>
        context.Groups
            .AsNoTracking()
            .CountAsync(group => group.TenantId == tenantId, cancellationToken);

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

    public async Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        // The grant belongs to a tenant: a role granted in another tenant says nothing
        // about this one.
        var entities = await context.UserRoles
            .AsNoTracking()
            .Where(role => role.TenantId == tenantId && role.UserId == userId)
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

    public async Task SaveUserAsync(User user, CancellationToken cancellationToken)
    {
        // The tracked row comes first: a user that was added in this unit of work is not
        // in the database yet, so the query alone would add it a second time.
        var entity = context.Users.Local.FirstOrDefault(stored =>
                stored.TenantId == user.TenantId && stored.UserId == user.UserId)
            ?? await context.Users
                .FirstOrDefaultAsync(
                    stored => stored.TenantId == user.TenantId && stored.UserId == user.UserId,
                    cancellationToken);

        if (entity is null)
        {
            context.Users.Add(user.ToEntity());
        }
        else
        {
            context.Entry(entity).CurrentValues.SetValues(user.ToEntity());
        }

        return;
    }

    public async Task SaveGroupAsync(Group group, CancellationToken cancellationToken)
    {
        var entity = context.Groups.Local.FirstOrDefault(stored =>
                stored.TenantId == group.TenantId && stored.GroupId == group.GroupId)
            ?? await context.Groups
                .FirstOrDefaultAsync(
                    stored => stored.TenantId == group.TenantId && stored.GroupId == group.GroupId,
                    cancellationToken);

        if (entity is null)
        {
            context.Groups.Add(group.ToEntity());
        }
        else
        {
            context.Entry(entity).CurrentValues.SetValues(group.ToEntity());
        }

        return;
    }

    public async Task SaveGroupMemberAsync(GroupMember membership, CancellationToken cancellationToken)
    {
        // The tracked row comes first: a membership that was added in this unit of work is
        // not in the database yet.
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

    public async Task ReplaceUserRolesAsync(
        string tenantId,
        string userId,
        IReadOnlyCollection<string> roleIds,
        DateTimeOffset grantedAtUtc,
        CancellationToken cancellationToken)
    {
        var wanted = new HashSet<string>(roleIds, StringComparer.Ordinal);

        // Only the grants of the tenant are read: the ones of another tenant are not the
        // caller's business and stay as they are.
        var stored = await context.UserRoles
            .Where(role => role.TenantId == tenantId && role.UserId == userId)
            .ToListAsync(cancellationToken);

        // The rows that were added in this unit of work are not in the database yet: they
        // are part of the list, so they are pruned with it.
        stored.AddRange(context.UserRoles.Local
            .Where(role =>
                string.Equals(role.TenantId, tenantId, StringComparison.Ordinal) &&
                string.Equals(role.UserId, userId, StringComparison.Ordinal)));

        foreach (var role in stored)
        {
            if (!wanted.Contains(role.RoleId))
            {
                // The role was taken away: the grant goes away with it.
                context.UserRoles.Remove(role);
            }
        }

        foreach (var roleId in wanted)
        {
            if (!stored.Any(role =>
                    string.Equals(role.RoleId, roleId, StringComparison.Ordinal) &&
                    string.Equals(role.UserId, userId, StringComparison.Ordinal)))
            {
                context.UserRoles.Add(
                    UserRole.Create(tenantId, userId, roleId, grantedAtUtc).ToEntity());
            }
        }
    }
}
