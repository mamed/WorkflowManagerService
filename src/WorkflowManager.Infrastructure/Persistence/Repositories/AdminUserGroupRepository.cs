using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The users and the groups of a tenant, as the administration of the tenant changes
/// them.
/// </summary>
/// <remarks>
/// The store of the administration is the store of the identity with the administration
/// added to it: the records of the administration are the users and the groups of the
/// tenant, and the identity of them is implemented once, in
/// <see cref="UserGroupRepository"/>.
/// </remarks>
public sealed class AdminUserGroupRepository
    : UserGroupRepository,
        IAdminSubjectRepository,
        IAdminGrantRepository,
        IAdminRecordRepository
{
    private readonly WorkflowManagerDbContext _context;

    public AdminUserGroupRepository(WorkflowManagerDbContext context)
        : base(context)
    {
        _context = context;
    }

    public async Task<Group?> GetGroupAsync(
        string tenantId,
        string groupId,
        CancellationToken cancellationToken)
    {
        var entity = await _context.Groups
            .AsNoTracking()
            .FirstOrDefaultAsync(
                group => group.TenantId == tenantId && group.GroupId == groupId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyList<SubjectRecord>> ListSubjectsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The list of the administration is **one** list: the users first, then the
        // groups, and inside each of them by name and by id. The page is cut by the
        // store: a tenant with many users and many groups must not load all of them to
        // draw its first page.
        var userCount = await CountUsersAsync(tenantId, cancellationToken);

        // The page is a slice of the one list: it holds the users that are left after the
        // offset, and then the groups that follow them — and the groups are cut by the
        // offset too, or every page would carry the first groups again.
        var usersInPage = (int)Math.Min(page.PageSize, Math.Max(0, userCount - page.Offset));
        var groupsInPage = page.PageSize - usersInPage;
        var groupsOffset = (int)Math.Max(0, page.Offset - userCount);

        var records = new List<SubjectRecord>(page.PageSize);

        if (usersInPage > 0)
        {
            var users = await _context.Users
                .AsNoTracking()
                .Where(user => user.TenantId == tenantId)
                .OrderBy(user => user.DisplayName)
                .ThenBy(user => user.UserId)
                .Skip(page.Offset)
                .Take(usersInPage)
                .ToListAsync(cancellationToken);

            records.AddRange(users.Select(user =>
                new UserRecord(user.UserId, user.DisplayName, user.IsActive, user.Version)));
        }

        if (groupsInPage > 0)
        {
            var groups = await _context.Groups
                .AsNoTracking()
                .Where(group => group.TenantId == tenantId)
                .OrderBy(group => group.Name)
                .ThenBy(group => group.GroupId)
                .Skip(groupsOffset)
                .Take(groupsInPage)
                .ToListAsync(cancellationToken);

            records.AddRange(groups.Select(group =>
                new GroupRecord(group.GroupId, group.Name, group.Description, group.Version)));
        }

        return records;
    }

    public async Task<int> CountSubjectsAsync(string tenantId, CancellationToken cancellationToken) =>
        await CountUsersAsync(tenantId, cancellationToken)
        + await CountGroupsAsync(tenantId, cancellationToken);

    public async Task<IReadOnlyList<User>> ListUsersPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The page is read from the store: the console of a tenant with many users does
        // not need every one of them to draw the first page.
        var entities = await _context.Users
            .AsNoTracking()
            .Where(user => user.TenantId == tenantId)
            .OrderBy(user => user.DisplayName)
            .ThenBy(user => user.UserId)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public Task<int> CountUsersAsync(string tenantId, CancellationToken cancellationToken) =>
        _context.Users
            .AsNoTracking()
            .CountAsync(user => user.TenantId == tenantId, cancellationToken);

    public async Task<IReadOnlyList<Group>> ListGroupsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The page is read from the store: the console of a tenant with many groups does
        // not need every one of them to draw the first page.
        var entities = await _context.Groups
            .AsNoTracking()
            .Where(group => group.TenantId == tenantId)
            .OrderBy(group => group.Name)
            .ThenBy(group => group.GroupId)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public Task<int> CountGroupsAsync(string tenantId, CancellationToken cancellationToken) =>
        _context.Groups
            .AsNoTracking()
            .CountAsync(group => group.TenantId == tenantId, cancellationToken);

    public async Task<IReadOnlyList<GroupMember>> ListGroupMembersAsync(
        string tenantId,
        IReadOnlyCollection<string> groupIds,
        CancellationToken cancellationToken)
    {
        if (groupIds.Count == 0)
        {
            return [];
        }

        var entities = await _context.GroupMembers
            .AsNoTracking()
            .Where(membership =>
                membership.TenantId == tenantId && groupIds.Contains(membership.GroupId))
            .ToListAsync(cancellationToken);

        entities.AddRange(_context.GroupMembers.Local.Where(membership =>
            string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
            groupIds.Contains(membership.GroupId)));

        return entities
            .Where(membership => _context.Entry(membership).State != EntityState.Deleted)
            .DistinctBy(membership => (membership.TenantId, membership.GroupId, membership.UserId))
            .Select(entity => entity.ToDomain())
            .ToArray();
    }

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
        var stored = await _context.GroupMembers
            .Where(membership => membership.TenantId == tenantId && membership.GroupId == groupId)
            .ToListAsync(cancellationToken);

        // The rows that were added in this unit of work are not in the database yet: they
        // are part of the list, so they are pruned with it.
        stored.AddRange(_context.GroupMembers.Local
            .Where(membership =>
                string.Equals(membership.TenantId, tenantId, StringComparison.Ordinal) &&
                string.Equals(membership.GroupId, groupId, StringComparison.Ordinal)));

        foreach (var membership in stored)
        {
            if (!wanted.Contains(membership.UserId))
            {
                // The user was taken out of the group: the membership goes away.
                _context.GroupMembers.Remove(membership);
            }
        }

        foreach (var userId in wanted)
        {
            if (!stored.Any(membership =>
                    string.Equals(membership.UserId, userId, StringComparison.Ordinal) &&
                    string.Equals(membership.GroupId, groupId, StringComparison.Ordinal)))
            {
                _context.GroupMembers.Add(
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
        var rows = await _context.Users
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
        var rows = await _context.Groups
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
        var rows = await _context.Users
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
    }

    public async Task RemoveGroupAsync(
        string tenantId,
        string groupId,
        CancellationToken cancellationToken)
    {
        // The rules that name the group go with it: a rule that names a group that is
        // not there any more never fires, and the administration would believe in it for
        // ever.
        var rules = await _context.Aces
            .Where(ace =>
                ace.SubjectType == SubjectType.Group.ToString()
                && ace.SubjectId == groupId
                && _context.Acls.Any(acl => acl.Id == ace.AclId && acl.TenantId == tenantId))
            .ToListAsync(cancellationToken);

        foreach (var rule in rules)
        {
            _context.Aces.Remove(rule);
        }

        var memberships = await _context.GroupMembers
            .Where(membership => membership.TenantId == tenantId && membership.GroupId == groupId)
            .ToListAsync(cancellationToken);

        foreach (var membership in memberships)
        {
            _context.GroupMembers.Remove(membership);
        }

        var entity = _context.Groups.Local.FirstOrDefault(stored =>
                stored.TenantId == tenantId && stored.GroupId == groupId)
            ?? await _context.Groups
                .FirstOrDefaultAsync(
                    stored => stored.TenantId == tenantId && stored.GroupId == groupId,
                    cancellationToken);

        if (entity is null)
        {
            throw new KeyNotFoundException($"The subject '{groupId}' does not exist.");
        }

        _context.Groups.Remove(entity);
    }
}
