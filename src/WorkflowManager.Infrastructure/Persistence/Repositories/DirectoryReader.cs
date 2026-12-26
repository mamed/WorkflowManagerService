using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Directory;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads the projection of the HR/AD directory.
/// </summary>
/// <remarks>
/// The projection is read on its own connection, like the trail of the platform: a read
/// of the directory is a read of what the platform knows about the people, and it does
/// not belong to the transaction of the request that asks for it.
/// </remarks>
public sealed class DirectoryReader(IDbContextFactory<WorkflowManagerDbContext> contextFactory) : IDirectoryReader
{
    public async Task<IReadOnlyList<DirectoryUser>> ListUsersAsync(
        DirectoryUserQuery query,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var entities = await Users(context, query)
            .OrderBy(user => user.DisplayName)
            .ThenBy(user => user.UserId)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<DirectoryUser?> FindUserAsync(
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await context.DirectoryUsers
            .AsNoTracking()
            .Where(user => user.TenantId == tenantId && user.UserId == userId)
            .FirstOrDefaultAsync(cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<Guid>>> ListManagedOrgUnitsAsync(
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentNullException.ThrowIfNull(userIds);

        if (userIds.Count == 0)
        {
            return new Dictionary<string, IReadOnlyList<Guid>>();
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        // The projection names the manager of every person: the units a person manages
        // are the units of the people they manage.
        var rows = await context.DirectoryUsers
            .AsNoTracking()
            .Where(user =>
                user.TenantId == tenantId
                && user.ManagerOf != null
                && userIds.Contains(user.ManagerOf))
            .Select(user => new { user.ManagerOf, user.OrgUnitId })
            .ToListAsync(cancellationToken);

        return rows
            .Where(row => row.ManagerOf is not null && row.OrgUnitId is not null)
            .GroupBy(row => row.ManagerOf!, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<Guid>)group
                    .Select(row => row.OrgUnitId!.Value)
                    .Distinct()
                    .ToArray(),
                StringComparer.Ordinal);
    }

    public async Task<int> CountUsersAsync(DirectoryUserQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await Users(context, query).CountAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DirectoryOrgUnit>> ListOrgUnitsAsync(
        DirectoryOrgUnitQuery query,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var entities = await OrgUnits(context, query)
            .OrderBy(unit => unit.Name)
            .ThenBy(unit => unit.OrgUnitId)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<int> CountOrgUnitsAsync(DirectoryOrgUnitQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await OrgUnits(context, query).CountAsync(cancellationToken);
    }

    /// <summary>
    /// The users of the tenant that match the query.
    /// </summary>
    /// <remarks>
    /// The tenant is the first thing the query asks for: a person of another tenant is
    /// never in the page, whatever else the caller asks for.
    /// </remarks>
    private static IQueryable<Entities.DirectoryUserEntity> Users(
        WorkflowManagerDbContext context,
        DirectoryUserQuery query)
    {
        var users = context.DirectoryUsers.Where(user => user.TenantId == query.TenantId);

        if (!query.IncludeInactive)
        {
            // A person who left the organisation is not offered as a routing target.
            users = users.Where(user => user.IsActive);
        }

        if (query.OrgUnitId is { } orgUnitId)
        {
            users = users.Where(user => user.OrgUnitId == orgUnitId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var fragment = $"%{query.Search.Trim()}%";

            users = users.Where(user =>
                EF.Functions.ILike(user.DisplayName, fragment)
                || EF.Functions.ILike(user.Email, fragment));
        }

        return users;
    }

    /// <summary>
    /// The units of the tenant that match the query.
    /// </summary>
    private static IQueryable<Entities.DirectoryOrgUnitEntity> OrgUnits(
        WorkflowManagerDbContext context,
        DirectoryOrgUnitQuery query)
    {
        var units = context.DirectoryOrgUnits.Where(unit => unit.TenantId == query.TenantId);

        if (query.ParentOrgUnitId is { } parentId)
        {
            units = units.Where(unit => unit.ParentOrgUnitId == parentId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var fragment = $"%{query.Search.Trim()}%";

            units = units.Where(unit =>
                EF.Functions.ILike(unit.Name, fragment)
                || (unit.NameAr != null && EF.Functions.ILike(unit.NameAr, fragment)));
        }

        return units;
    }
}
