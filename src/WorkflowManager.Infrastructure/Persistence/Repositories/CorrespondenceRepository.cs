using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;
namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The row that was read is tracked, so the changes of the aggregate are written on it
/// when the unit of work commits. The store never commits: the item and the record of
/// its movement land in one transaction.
/// </remarks>
public sealed class CorrespondenceRepository(WorkflowManagerDbContext context) : ICorrespondenceRepository
{
    private readonly Dictionary<Guid, CorrespondenceEntity> _tracked = [];

    public async Task<Correspondence?> FindAsync(
        Guid id,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.Correspondences
            .FirstOrDefaultAsync(
                correspondence =>
                    correspondence.Id == id && correspondence.TenantId == tenantId,
                cancellationToken);

        if (entity is null)
        {
            return null;
        }

        _tracked[entity.Id] = entity;

        return entity.ToDomain();
    }

    public async Task<Correspondence?> FindByPlaceholderAsync(
        Guid draftPlaceholder,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var entity = await context.Correspondences
            .AsNoTracking()
            .FirstOrDefaultAsync(
                correspondence =>
                    correspondence.DraftPlaceholder == draftPlaceholder &&
                    correspondence.TenantId == tenantId,
                cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<IReadOnlyDictionary<Guid, CorrespondenceClassification>> ClassificationsAsync(
        IReadOnlyCollection<Guid> ids,
        string tenantId,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, CorrespondenceClassification>();
        }

        var entities = await context.Correspondences
            .AsNoTracking()
            .Where(correspondence => ids.Contains(correspondence.Id) && correspondence.TenantId == tenantId)
            .Select(correspondence => new { correspondence.Id, correspondence.Classification })
            .ToListAsync(cancellationToken);

        var levels = new Dictionary<Guid, CorrespondenceClassification>();

        foreach (var entity in entities)
        {
            if (CorrespondenceClassifications.TryParse(entity.Classification, out var level))
            {
                levels[entity.Id] = level;
            }
        }

        return levels;
    }

    public async Task AddAsync(Correspondence correspondence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(correspondence);

        var entity = new CorrespondenceEntity();
        correspondence.ApplyTo(entity);

        _tracked[correspondence.Id] = entity;

        await context.Correspondences.AddAsync(entity, cancellationToken);
    }

    public Task SaveAsync(Correspondence correspondence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(correspondence);

        if (!_tracked.TryGetValue(correspondence.Id, out var entity))
        {
            // The item was not read through this store, so there is no row to write on:
            // a change of an item that was not read is a mistake of the caller and not a
            // fact about the data.
            throw new InvalidOperationException(
                $"The correspondence '{correspondence.Id}' was not read before it was written.");
        }

        correspondence.ApplyTo(entity);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Takes the item back, if the row still holds what the command expects.
    /// </summary>
    /// <remarks>
    /// The row is written in one statement, and the statement carries the guards of the
    /// recall: the version, the state, the holder and the absence of a first view. A
    /// recall that lost the race against a read changes no row.
    /// </remarks>
    public async Task<bool> TryRecallAsync(
        CorrespondenceRecallCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var affected = await context.Correspondences
            .Where(correspondence =>
                correspondence.Id == command.Id &&
                correspondence.TenantId == command.TenantId &&
                correspondence.Version == command.ExpectedVersion &&
                correspondence.State == command.ExpectedState &&
                correspondence.HolderUserId == command.ExpectedHolderUserId &&
                correspondence.FirstViewAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(correspondence => correspondence.State, command.NewState)
                    .SetProperty(correspondence => correspondence.HolderUserId, command.NewHolderUserId)
                    .SetProperty(correspondence => correspondence.UpdatedAtUtc, command.AtUtc)
                    .SetProperty(correspondence => correspondence.Version, command.NewVersion),
                cancellationToken);

        if (affected == 1)
        {
            // The row was written by the statement above, and the row this store holds is
            // the one it had before: it is dropped, so that nothing writes it again.
            Forget(command.Id);
        }

        return affected == 1;
    }

    /// <summary>
    /// Records the opening of the item by its holder, if it was not opened yet.
    /// </summary>
    /// <remarks>
    /// The row is written in one statement, and the statement carries the guards of the
    /// opening: the holder and the absence of a first view. The version of the item is
    /// not touched: the opening of an item is not a change of the item.
    /// </remarks>
    public async Task<bool> TryMarkFirstViewAsync(
        Guid id,
        string tenantId,
        string readerUserId,
        DateTimeOffset atUtc,
        CancellationToken cancellationToken)
    {
        var affected = await context.Correspondences
            .Where(correspondence =>
                correspondence.Id == id &&
                correspondence.TenantId == tenantId &&
                correspondence.HolderUserId == readerUserId &&
                correspondence.FirstViewAtUtc == null &&
                correspondence.State != CorrespondenceStates.Draft)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(correspondence => correspondence.FirstViewAtUtc, atUtc),
                cancellationToken);

        if (affected == 1)
        {
            // The row was written by the statement above, and the row this store holds is
            // the one it had before: it is dropped, so that nothing writes it again.
            Forget(id);
        }

        return affected == 1;
    }

    /// <summary>
    /// Drops the row this store holds: the row was written by a statement of its own, and
    /// the row this store holds is the one it had before that statement.
    /// </summary>
    private void Forget(Guid id)
    {
        if (!_tracked.Remove(id, out var entity))
        {
            return;
        }

        context.Entry(entity).State = EntityState.Detached;
    }

    public async Task<int> CountInBoxAsync(
        CorrespondenceBoxFilter filter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        return await Query(filter)
            .CountAsync(cancellationToken);
    }

    /// <summary>
    /// The items that are hidden and whose moment of return has passed.
    /// </summary>
    /// <remarks>
    /// The round reads the items of every tenant at once: the hidden box is a flag of
    /// the item, and a flag that waits for a moment is given back by the round and not
    /// by a request of a caller. The items are read without tracking, because the round
    /// reads them again in the scope of their own write.
    /// </remarks>
    public async Task<IReadOnlyList<Correspondence>> ListHiddenExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var entities = await context.Correspondences
            .Where(correspondence =>
                correspondence.IsHidden &&
                correspondence.HiddenUntilUtc != null &&
                correspondence.HiddenUntilUtc <= now)
            .OrderBy(correspondence => correspondence.HiddenUntilUtc)
            .ThenBy(correspondence => correspondence.Id)
            .Take(batchSize)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return entities.Select(entity => entity.ToDomain()).ToArray();
    }

    public async Task<CorrespondenceBoxPage> PageInBoxAsync(
        CorrespondenceBoxFilter filter,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);

        var query = Query(filter);

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(correspondence => correspondence.CreatedAtUtc)
            .ThenByDescending(correspondence => correspondence.Id)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return new CorrespondenceBoxPage(
            items.Select(entity => entity.ToDomain()).ToArray(),
            total);
    }

    /// <summary>
    /// The items of the box of the caller.
    /// </summary>
    /// <remarks>
    /// The box follows the state of the item, the user who holds it and the flag that
    /// hides it: an item that is hidden is in the hidden box and in no other one. The
    /// level of the item is the default-deny of §4.5: an item of a level the caller did
    /// not ask for is not in the list, whatever the state of it.
    /// <para>
    /// The rule of the box comes from the domain
    /// (<see cref="CorrespondenceBoxRules"/>), so the store that reads a box and the
    /// store that searches over the boxes see the same items.
    /// </para>
    /// </remarks>
    private IQueryable<CorrespondenceEntity> Query(CorrespondenceBoxFilter filter)
    {
        var rule = CorrespondenceBoxRules.Of(filter.Box);

        var query = rule.IsMembershipBox
            ? MembershipQuery(filter, rule.MembershipType!.Value)
            : context.Correspondences
                .Where(correspondence =>
                    correspondence.TenantId == filter.TenantId &&
                    correspondence.HolderUserId == filter.HolderUserId);

        if (rule.States.Count > 0)
        {
            var states = rule.States
                .Select(state => state.ToWire())
                .ToArray();

            query = query.Where(correspondence => states.Contains(correspondence.State));
        }

        if (rule.ExcludesHidden)
        {
            // The flag that hides an item belongs to the holder of the item: the drafts,
            // the inbox and the sent do not hold a hidden item, and the archive does.
            query = query.Where(correspondence => !correspondence.IsHidden);
        }

        if (rule.RequiresHidden)
        {
            // The hidden box is the one box that asks for the flag: it holds the items the
            // caller hid, whatever their state is.
            query = query.Where(correspondence => correspondence.IsHidden);
        }

        // The rule of the total order lives in the filter, so the store of the platform
        // and the store of the tests exclude the same levels.
        var levels = filter.AllowedLevels
            .Select(level => level.ToWire())
            .ToArray();

        query = query.Where(correspondence => levels.Contains(correspondence.Classification));

        return query;
    }

    /// <summary>
    /// The items of the caller that a membership of his own puts in a box of his own.
    /// </summary>
    private IQueryable<CorrespondenceEntity> MembershipQuery(
        CorrespondenceBoxFilter filter,
        CorrespondenceMembershipType membershipType)
    {
        var items = context.CorrespondenceMemberships
            .Where(membership =>
                membership.TenantId == filter.TenantId &&
                membership.UserId == filter.HolderUserId &&
                membership.MembershipType == membershipType.ToWire())
            .Select(membership => membership.CorrespondenceId);

        return context.Correspondences
            .Where(correspondence =>
                correspondence.TenantId == filter.TenantId &&
                items.Contains(correspondence.Id));
    }

    /// <summary>
    /// The number of the items the caller created and sent, day by day, over a period.
    /// </summary>
    /// <remarks>
    /// The count is read in one statement: the days of the items that were created and
    /// the days of the items that left the office are two sets of days, and the answer
    /// holds one row per day that one of the two sets holds.
    /// </remarks>
    public async Task<IReadOnlyList<CorrespondenceDayCount>> CountDaysAsync(
        CorrespondenceDashboardFilter filter,
        DateOnly fromDay,
        DateOnly toDay,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var parameters = new SqlParameters();

        var tenantIndex = parameters.Add(filter.TenantId);
        var creatorIndex = parameters.Add(filter.UserId);
        var holderIndex = parameters.Add(filter.UserId);
        var levels = parameters.Add(filter.AllowedLevels.Select(level => level.ToWire()).ToArray());

        var stateIndices = new[]
            {
                CorrespondenceState.Sent,
                CorrespondenceState.Dispatched,
            }
            .Select(state => parameters.Add(state.ToWire()))
            .ToArray();

        var states = string.Join(", ", stateIndices.Select(SqlParameters.Placeholder));

        var fromIndex = parameters.Add(FromUtc(fromDay));
        var toIndex = parameters.Add(FromUtc(toDay));

        var sql =
            $$"""
              WITH created AS (
                  SELECT (c."CreatedAtUtc" AT TIME ZONE 'UTC')::date AS "Day",
                         COUNT(*)::int AS "Created"
                  FROM workflow_mgr.correspondences c
                  WHERE c."TenantId" = {{SqlParameters.Placeholder(tenantIndex)}}
                    AND c."CreatedByUserId" = {{SqlParameters.Placeholder(creatorIndex)}}
                    AND c."Classification" = ANY ({{SqlParameters.Placeholder(levels)}})
                    AND c."CreatedAtUtc" >= {{SqlParameters.Placeholder(fromIndex)}}
                    AND c."CreatedAtUtc" < {{SqlParameters.Placeholder(toIndex)}}
                  GROUP BY 1
              ),
              sent AS (
                  SELECT (c."UpdatedAtUtc" AT TIME ZONE 'UTC')::date AS "Day",
                         COUNT(*)::int AS "Sent"
                  FROM workflow_mgr.correspondences c
                  WHERE c."TenantId" = {{SqlParameters.Placeholder(tenantIndex)}}
                    AND c."HolderUserId" = {{SqlParameters.Placeholder(holderIndex)}}
                    AND c."State" IN ({{states}})
                    AND c."Classification" = ANY ({{SqlParameters.Placeholder(levels)}})
                    AND c."UpdatedAtUtc" >= {{SqlParameters.Placeholder(fromIndex)}}
                    AND c."UpdatedAtUtc" < {{SqlParameters.Placeholder(toIndex)}}
                  GROUP BY 1
              )
              SELECT COALESCE(created."Day", sent."Day") AS "Day",
                     COALESCE(created."Created", 0) AS "Created",
                     COALESCE(sent."Sent", 0) AS "Sent"
              FROM created
              FULL OUTER JOIN sent ON sent."Day" = created."Day"
              ORDER BY 1
              """;

        var rows = await context.Database
            .SqlQueryRaw<DayCountRow>(sql, parameters.Values)
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new CorrespondenceDayCount(row.Day, row.Created, row.Sent))
            .ToArray();
    }

    /// <summary>
    /// The moment the day begins, in UTC.
    /// </summary>
    private static DateTime FromUtc(DateOnly day) =>
        day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    /// <summary>One day of the answer of the dashboard.</summary>
    private sealed class DayCountRow
    {
        public DateOnly Day { get; set; }

        public int Created { get; set; }

        public int Sent { get; set; }
    }
}
