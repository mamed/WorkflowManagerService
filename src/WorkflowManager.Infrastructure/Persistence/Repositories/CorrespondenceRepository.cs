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
    /// The two boxes that need a membership of their own — the CCed box and the Follow Up
    /// box — do not follow from the holder: they hold the items of the memberships of the
    /// caller. The flag that hides an item is the flag of its **holder**, so it is honoured
    /// in the boxes of the holder and not in the box of an officer who watches the item.
    /// </para>
    /// </remarks>
    private IQueryable<CorrespondenceEntity> Query(CorrespondenceBoxFilter filter)
    {
        var query = filter.Box is CorrespondenceBox.Cced or CorrespondenceBox.FollowUp
            ? MembershipQuery(filter)
            : context.Correspondences
                .Where(correspondence =>
                    correspondence.TenantId == filter.TenantId &&
                    correspondence.HolderUserId == filter.HolderUserId);

        query = filter.Box switch
        {
            CorrespondenceBox.Drafts => query.Where(correspondence =>
                !correspondence.IsHidden && correspondence.State == CorrespondenceStates.Draft),
            CorrespondenceBox.Inbox => query.Where(correspondence =>
                !correspondence.IsHidden &&
                (correspondence.State == CorrespondenceStates.PendingSignature ||
                 correspondence.State == CorrespondenceStates.InProgress ||
                 correspondence.State == CorrespondenceStates.Signed)),
            CorrespondenceBox.Sent => query.Where(correspondence =>
                !correspondence.IsHidden &&
                (correspondence.State == CorrespondenceStates.Sent ||
                 correspondence.State == CorrespondenceStates.Dispatched)),
            CorrespondenceBox.Archive => query.Where(correspondence =>
                correspondence.State == CorrespondenceStates.Archived),
            CorrespondenceBox.Cced => query,
            CorrespondenceBox.FollowUp => query,
            _ => throw new ArgumentOutOfRangeException(
                nameof(filter),
                filter.Box,
                "The box is not known."),
        };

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
    private IQueryable<CorrespondenceEntity> MembershipQuery(CorrespondenceBoxFilter filter)
    {
        var membershipType = filter.Box == CorrespondenceBox.Cced
            ? CorrespondenceMembershipType.Cc
            : CorrespondenceMembershipType.FollowUp;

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
}
