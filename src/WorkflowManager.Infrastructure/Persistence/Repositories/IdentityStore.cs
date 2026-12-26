using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The reads and the writes of the identity that the store of the identity and the store
/// of the administration share.
/// </summary>
/// <remarks>
/// The identity of a caller and the records of the administration are the same rows: a
/// user of the administration is a user of the tenant. The implementation of the shared
/// part lives here, so the two stores cannot drift from each other.
/// </remarks>
internal static class IdentityStore
{
    /// <summary>One user of one tenant.</summary>
    public static async Task<User?> GetUserAsync(
        WorkflowManagerDbContext context,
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

    /// <summary>The roles of a user within one tenant.</summary>
    public static async Task<IReadOnlyList<UserRole>> ListUserRolesAsync(
        WorkflowManagerDbContext context,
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

        // The grants that were written in this unit of work are not in the database yet,
        // and the answer of the request must show them: a request that granted a role and
        // answered that the user holds none is an answer that lies.
        entities.AddRange(context.UserRoles.Local.Where(role =>
            string.Equals(role.TenantId, tenantId, StringComparison.Ordinal) &&
            string.Equals(role.UserId, userId, StringComparison.Ordinal)));

        return entities
            // A grant that the request took away is marked for the removal and it stays
            // tracked until the commit: the answer of the request does not show what the
            // request removed.
            .Where(role => context.Entry(role).State != EntityState.Deleted)
            .DistinctBy(role => (role.TenantId, role.UserId, role.RoleId))
            .Select(entity => entity.ToDomain())
            .ToArray();
    }

    /// <summary>Writes a user of the tenant.</summary>
    public static async Task SaveUserAsync(
        WorkflowManagerDbContext context,
        User user,
        CancellationToken cancellationToken)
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

        context.Entry(entity).CurrentValues.SetValues(values);
    }

    /// <summary>Writes a group of the tenant.</summary>
    public static async Task SaveGroupAsync(
        WorkflowManagerDbContext context,
        Group group,
        CancellationToken cancellationToken)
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

    /// <summary>
    /// Replaces the roles of a user within one tenant: the roles that are not in the
    /// list are taken away, and the ones that are in it are written.
    /// </summary>
    public static async Task ReplaceUserRolesAsync(
        WorkflowManagerDbContext context,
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
