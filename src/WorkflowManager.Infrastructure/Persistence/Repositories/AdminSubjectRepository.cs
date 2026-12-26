using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// The users and the groups of a tenant, read as the administration of the tenant reads
/// them.
/// </summary>
/// <remarks>
/// The store is the reading of the records: one group, the pages of the users and of the
/// groups, and the counts of a page. The rows of the identity itself are shared with the
/// store of the identity through <see cref="IdentityStore"/>, and the writes are a store
/// of their own — <see cref="AdminRecordRepository"/>.
/// </remarks>
public sealed class AdminSubjectRepository(WorkflowManagerDbContext context)
    : IAdminSubjectRepository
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

    public async Task<Group?> GetGroupAsync(
        string tenantId,
        string groupId,
        CancellationToken cancellationToken)
    {
        var entity = await context.Groups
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
            var users = await context.Users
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
            var groups = await context.Groups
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
        var entities = await context.Users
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
        context.Users
            .AsNoTracking()
            .CountAsync(user => user.TenantId == tenantId, cancellationToken);

    public async Task<IReadOnlyList<Group>> ListGroupsPageAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        // The page is read from the store: the console of a tenant with many groups does
        // not need every one of them to draw the first page.
        var entities = await context.Groups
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
        context.Groups
            .AsNoTracking()
            .CountAsync(group => group.TenantId == tenantId, cancellationToken);
}
