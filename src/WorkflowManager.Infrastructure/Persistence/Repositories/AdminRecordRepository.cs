using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The users and the groups of a tenant, written as the administration of the tenant
/// changes them.
/// </summary>
/// <remarks>
/// The store is the writing of the records: the row of a user and a group, its version,
/// its state, its members and its removal. The rows of the identity itself are shared
/// with the store of the identity through <see cref="IdentityStore"/>, and the reading
/// is a store of its own — <see cref="AdminSubjectRepository"/>.
/// </remarks>
public sealed class AdminRecordRepository(WorkflowManagerDbContext context)
    : IAdminRecordRepository
{
    private readonly IdentityStore _identity = new(context);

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

    public async Task ReplaceGroupMembersAsync(
        string tenantId,
        string groupId,
        IReadOnlyCollection<string> userIds,
        DateTimeOffset joinedAtUtc,
        CancellationToken cancellationToken)
    {
        var wanted = new HashSet<string>(userIds, StringComparer.Ordinal);

        // Only the memberships of the group of the tenant are read: the ones of another
        // tenant are not the caller's business and stay as they are.
        var stored = await context.GroupMembers
            .Where(membership => membership.TenantId == tenantId && membership.GroupId == groupId)
            .ToListAsync(cancellationToken);

        // The rows that were added in this unit of work are not in the database yet: they
        // are part of the list, so they are pruned with it.
        stored.AddRange(context.GroupMembers.Local
            .Where(membership =>
                string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
                string.Equals(membership.GroupId, groupId, StringComparison.Ordinal)));

        foreach (var membership in stored)
        {
            if (!wanted.Contains(membership.UserId))
            {
                // The user was taken out of the group: the membership goes away.
                context.GroupMembers.Remove(membership);
            }
        }

        foreach (var userId in wanted)
        {
            if (!stored.Any(membership =>
                    string.Equals(membership.UserId, userId, StringComparison.Ordinal) &&
                    string.Equals(membership.GroupId, groupId, StringComparison.Ordinal)))
            {
                context.GroupMembers.Add(
                    GroupMember.Create(tenantId, groupId, userId, joinedAtUtc).ToEntity());
            }
        }
    }

    public async Task<bool> TryUpdateUserAsync(
        string tenantId,
        string userId,
        int expectedVersion,
        string displayName,
        bool isActive,
        CancellationToken cancellationToken)
    {
        // The version of the row is in the statement itself: a write that lost the race
        // against another one changes no row, and the caller is told that the record
        // moved on under its hand.
        var rows = await context.Users
            .Where(user =>
                user.TenantId == tenantId
                && user.UserId == userId
                && user.Version == expectedVersion)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(user => user.DisplayName, displayName)
                    .SetProperty(user => user.IsActive, isActive)
                    .SetProperty(user => user.Version, user => user.Version + 1),
                cancellationToken);

        if (rows == 1)
        {
            // The statement wrote the row without the change tracker seeing it: a
            // tracked row of the same unit of work keeps the values it had, and a read
            // of it in that unit of work would answer with the row of before the write.
            var tracked = context.Users.Local.FirstOrDefault(stored =>
                stored.TenantId == tenantId && stored.UserId == userId);

            if (tracked is not null)
            {
                tracked.DisplayName = displayName;
                tracked.IsActive = isActive;
                tracked.Version = expectedVersion + 1;
            }
        }

        return rows == 1;
    }

    public async Task<bool> TryUpdateGroupAsync(
        string tenantId,
        string groupId,
        int expectedVersion,
        string name,
        string description,
        CancellationToken cancellationToken)
    {
        var rows = await context.Groups
            .Where(group =>
                group.TenantId == tenantId
                && group.GroupId == groupId
                && group.Version == expectedVersion)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(group => group.Name, name)
                    .SetProperty(group => group.Description, description)
                    .SetProperty(group => group.Version, group => group.Version + 1),
                cancellationToken);

        if (rows == 1)
        {
            // The statement wrote the row without the change tracker seeing it: see
            // the note of the change of a user.
            var tracked = context.Groups.Local.FirstOrDefault(stored =>
                stored.TenantId == tenantId && stored.GroupId == groupId);

            if (tracked is not null)
            {
                tracked.Name = name;
                tracked.Description = description;
                tracked.Version = expectedVersion + 1;
            }
        }

        return rows == 1;
    }

    public async Task DisableUserAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        // A user is disabled and not deleted: the trail of the tenant names the user, and
        // a deleted user would leave a hole in it. The write carries the version of the
        // row in its own statement, so it cannot undo a change that moved the row on.
        var rows = await context.Users
            .Where(user => user.TenantId == tenantId && user.UserId == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(user => user.IsActive, false)
                    .SetProperty(user => user.Version, user => user.Version + 1),
                cancellationToken);

        if (rows == 0)
        {
            throw new KeyNotFoundException($"The subject '{userId}' does not exist.");
        }

        // The statement wrote the row without the change tracker seeing it: see the
        // note of the change of a user.
        var tracked = context.Users.Local.FirstOrDefault(stored =>
            stored.TenantId == tenantId && stored.UserId == userId);

        if (tracked is not null)
        {
            tracked.IsActive = false;
            tracked.Version += 1;
        }
    }

    public async Task RemoveGroupAsync(
        string tenantId,
        string groupId,
        CancellationToken cancellationToken)
    {
        // The rules that name the group go with it: a rule that names a group that is
        // not there any more never fires, and the administration would believe in it for
        // ever.
        var rules = await context.Aces
            .Where(ace =>
                ace.SubjectType == SubjectType.Group.ToString()
                && ace.SubjectId == groupId
                && context.Acls.Any(acl => acl.Id == ace.AclId && acl.TenantId == tenantId))
            .ToListAsync(cancellationToken);

        foreach (var rule in rules)
        {
            context.Aces.Remove(rule);
        }

        var memberships = await context.GroupMembers
            .Where(membership => membership.TenantId == tenantId && membership.GroupId == groupId)
            .ToListAsync(cancellationToken);

        foreach (var membership in memberships)
        {
            context.GroupMembers.Remove(membership);
        }

        var entity = context.Groups.Local.FirstOrDefault(stored =>
                stored.TenantId == tenantId && stored.GroupId == groupId)
            ?? await context.Groups
                .FirstOrDefaultAsync(
                    stored => stored.TenantId == tenantId && stored.GroupId == groupId,
                    cancellationToken);

        if (entity is null)
        {
            throw new KeyNotFoundException($"The subject '{groupId}' does not exist.");
        }

        context.Groups.Remove(entity);
    }
}
