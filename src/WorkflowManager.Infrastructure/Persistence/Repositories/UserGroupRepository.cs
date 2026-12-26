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
/// writes of the provider. The store of the administration is a store of its own, and it
/// is this one with the administration added to it:
/// <see cref="AdminUserGroupRepository"/>.
/// </remarks>
public class UserGroupRepository(WorkflowManagerDbContext context) : IUserGroupRepository
{
    public async Task<User?> GetUserAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        // The tenant is part of the key: the user of another tenant is not this one.
        var entity = await context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(
                user => user.TenantId == tenantId && user.UserId == userId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<User>> ListUsersAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        // The users of the tenant that are in the given ids, in one read: a caller that
        // asks for many of them does not ask once for each.
        var entities = await context.Users
            .AsNoTracking()
            .Where(user => user.TenantId == tenantId && userIds.Contains(user.UserId))
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        // The grant belongs to a tenant: a role granted in another tenant says nothing
        // about this one.
        var entities = await context.UserRoles
            .AsNoTracking()
            .Where(role => role.TenantId == tenantId && userIds.Contains(role.UserId))
            .ToListAsync(cancellationToken);

        // The grants that were written in this unit of work are not in the database yet,
        // and the answer of the request must show them: a request that granted a role and
        // answered that the user holds none is an answer that lies.
        entities.AddRange(context.UserRoles.Local.Where(role =>
            string.Equals(role.TenantId, tenantId, StringComparison.Ordinal) &&
            userIds.Contains(role.UserId)));

        return entities
            // A grant that the request took away is marked for the removal and it stays
            // tracked until the commit: the answer of the request does not show what the
            // request removed.
            .Where(role => context.Entry(role).State != EntityState.Deleted)
            .DistinctBy(role => (role.TenantId, role.UserId, role.RoleId))
            .Select(entity => entity.ToDomain())
            .ToArray();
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
            return;
        }

        var values = user.ToEntity();

        // The version of the record belongs to the administration: it is the token of
        // its compare-and-set, and the sync of the identity provider does not lower
        // it. A caller that holds a version would otherwise see it move under its
        // hand every time the provider writes the identity.
        values.Version = entity.Version;

        // The state of the record belongs to the administration as well: a user that the
        // administration disabled stays disabled, and the sync of the identity provider
        // does not enable it again. The provider says who the person is, and the
        // administration says whether the person may act.
        values.IsActive = entity.IsActive;

        context.Entry(entity).CurrentValues.SetValues(values);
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
            return;
        }

        var values = group.ToEntity();

        // The version of the record belongs to the administration: the sync of the
        // identity provider does not lower it.
        values.Version = entity.Version;

        context.Entry(entity).CurrentValues.SetValues(values);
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
