using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The correspondences of the CMS, in memory: what the platform wrote and what a caller
/// may read back.
/// </summary>
public sealed class FakeCorrespondenceRepository : ICorrespondenceRepository
{
    /// <summary>
    /// The memberships of the callers: the two boxes that need a membership of their own
    /// hold the items of those memberships, so the store has to know them.
    /// </summary>
    private readonly FakeCorrespondenceMembershipRepository? _memberships;

    public FakeCorrespondenceRepository(FakeCorrespondenceMembershipRepository? memberships = null) =>
        _memberships = memberships;

    public Dictionary<Guid, Correspondence> Correspondences { get; } = [];

    /// <summary>The writes the store was asked for, so a test can see that they happened.</summary>
    public int Writes { get; private set; }

    /// <summary>
    /// A hook the test uses to change the item between the moment the handler reads it
    /// and the moment the store writes it: that is the race the recall has to refuse.
    /// </summary>
    public Action? BeforeRecall { get; set; }

    public Task<Correspondence?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken)
    {
        if (!Correspondences.TryGetValue(id, out var correspondence))
        {
            return Task.FromResult<Correspondence?>(null);
        }

        // The item of another tenant is not this one.
        return Task.FromResult<Correspondence?>(
            string.Equals(correspondence.TenantId, tenantId, StringComparison.Ordinal)
                ? correspondence
                : null);
    }

    public Task<Correspondence?> FindByPlaceholderAsync(
        Guid draftPlaceholder,
        string tenantId,
        CancellationToken cancellationToken) =>
        Task.FromResult<Correspondence?>(Correspondences.Values
            .FirstOrDefault(correspondence =>
                correspondence.DraftPlaceholder == draftPlaceholder &&
                string.Equals(correspondence.TenantId, tenantId, StringComparison.Ordinal)));

    public Task<IReadOnlyDictionary<Guid, CorrespondenceClassification>> ClassificationsAsync(
        IReadOnlyCollection<Guid> ids,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var levels = new Dictionary<Guid, CorrespondenceClassification>();

        foreach (var id in ids)
        {
            var correspondence = Correspondences.TryGetValue(id, out var found) ? found : null;

            if (correspondence is not null &&
                string.Equals(correspondence.TenantId, tenantId, StringComparison.Ordinal))
            {
                levels[id] = correspondence.Classification;
            }
        }

        return Task.FromResult<IReadOnlyDictionary<Guid, CorrespondenceClassification>>(levels);
    }

    public Task AddAsync(Correspondence correspondence, CancellationToken cancellationToken)
    {
        Correspondences[correspondence.Id] = correspondence;
        Writes++;

        return Task.CompletedTask;
    }

    public Task SaveAsync(Correspondence correspondence, CancellationToken cancellationToken)
    {
        Correspondences[correspondence.Id] = correspondence;
        Writes++;

        return Task.CompletedTask;
    }

    /// <summary>
    /// Takes the item back, if the row still holds what the command expects.
    /// </summary>
    /// <remarks>
    /// The guards are the ones of the store: the row of another tenant is not this one,
    /// the row must still carry the version, the state and the holder of the command,
    /// and it must not have been read yet.
    /// </remarks>
    public Task<bool> TryRecallAsync(
        CorrespondenceRecallCommand command,
        CancellationToken cancellationToken)
    {
        if (!Correspondences.TryGetValue(command.Id, out var correspondence))
        {
            return Task.FromResult(false);
        }

        // The item may change between the moment the handler read it and the moment the
        // store writes it: the guards below have to see it.
        BeforeRecall?.Invoke();

        if (!string.Equals(correspondence.TenantId, command.TenantId, StringComparison.Ordinal) ||
            correspondence.Version != command.ExpectedVersion ||
            !string.Equals(correspondence.State.ToWire(), command.ExpectedState, StringComparison.Ordinal) ||
            !string.Equals(correspondence.HolderUserId, command.ExpectedHolderUserId, StringComparison.Ordinal) ||
            correspondence.FirstViewAtUtc is not null)
        {
            return Task.FromResult(false);
        }

        correspondence.ApplyRecall(command);

        return Task.FromResult(true);
    }

    /// <summary>
    /// Records the opening of the item by its holder, if it was not opened yet.
    /// </summary>
    public Task<bool> TryMarkFirstViewAsync(
        Guid id,
        string tenantId,
        string readerUserId,
        DateTimeOffset atUtc,
        CancellationToken cancellationToken)
    {
        if (!Correspondences.TryGetValue(id, out var correspondence))
        {
            return Task.FromResult(false);
        }

        if (!string.Equals(correspondence.TenantId, tenantId, StringComparison.Ordinal) ||
            !string.Equals(correspondence.HolderUserId, readerUserId, StringComparison.Ordinal) ||
            correspondence.FirstViewAtUtc is not null ||
            correspondence.IsDraft)
        {
            return Task.FromResult(false);
        }

        correspondence.MarkFirstView(atUtc);

        return Task.FromResult(true);
    }

    public Task<int> CountInBoxAsync(
        CorrespondenceBoxFilter filter,
        CancellationToken cancellationToken) =>
        Task.FromResult(ItemsOf(filter).Count());

    /// <summary>
    /// The number of the items the caller created and sent, day by day.
    /// </summary>
    /// <remarks>
    /// The store counts the days of the items of the caller: an item of another holder is
    /// not counted, and an item of a level the caller may not see is not counted either.
    /// </remarks>
    public Task<IReadOnlyList<CorrespondenceDayCount>> CountDaysAsync(
        CorrespondenceDashboardFilter filter,
        DateOnly fromDay,
        DateOnly toDay,
        CancellationToken cancellationToken)
    {
        var items = Correspondences.Values
            .Where(correspondence =>
                string.Equals(correspondence.TenantId, filter.TenantId, StringComparison.Ordinal) &&
                filter.AllowedLevels.Contains(correspondence.Classification))
            .ToArray();

        var days = new Dictionary<DateOnly, CorrespondenceDayCount>();

        foreach (var item in items.Where(item =>
                     string.Equals(item.CreatedByUserId, filter.UserId, StringComparison.Ordinal)))
        {
            var day = DateOnly.FromDateTime(item.CreatedAtUtc.UtcDateTime);

            if (day < fromDay || day >= toDay)
            {
                continue;
            }

            days[day] = days.TryGetValue(day, out var found)
                ? found with { Created = found.Created + 1 }
                : new CorrespondenceDayCount(day, 1, 0);
        }

        foreach (var item in items.Where(item =>
                     string.Equals(item.HolderUserId, filter.UserId, StringComparison.Ordinal) &&
                     item.State is CorrespondenceState.Sent or CorrespondenceState.Dispatched))
        {
            var day = DateOnly.FromDateTime(item.UpdatedAtUtc.UtcDateTime);

            if (day < fromDay || day >= toDay)
            {
                continue;
            }

            days[day] = days.TryGetValue(day, out var found)
                ? found with { Sent = found.Sent + 1 }
                : new CorrespondenceDayCount(day, 0, 1);
        }

        return Task.FromResult<IReadOnlyList<CorrespondenceDayCount>>(
            days.Values.OrderBy(day => day.Day).ToArray());
    }

    /// <summary>
    /// The items that are hidden and whose moment of return has passed.
    /// </summary>
    public Task<IReadOnlyList<Correspondence>> ListHiddenExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var items = Correspondences.Values
            .Where(correspondence =>
                correspondence.IsHidden &&
                correspondence.HiddenUntilUtc is { } until &&
                until <= now)
            .OrderBy(correspondence => correspondence.HiddenUntilUtc)
            .Take(batchSize)
            .ToArray();

        return Task.FromResult<IReadOnlyList<Correspondence>>(items);
    }

    public Task<CorrespondenceBoxPage> PageInBoxAsync(
        CorrespondenceBoxFilter filter,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var items = ItemsOf(filter)
            .OrderByDescending(correspondence => correspondence.CreatedAtUtc)
            .ThenByDescending(correspondence => correspondence.Id)
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToArray();

        return Task.FromResult(new CorrespondenceBoxPage(items, ItemsOf(filter).Count()));
    }

    /// <summary>
    /// The items of the box of the caller, as the store computes them.
    /// </summary>
    /// <remarks>
    /// The two boxes that need a membership of their own do not follow from the holder:
    /// they hold the items of the memberships of the caller, and the store reads them
    /// from the memberships.
    /// </remarks>
    private IEnumerable<Correspondence> ItemsOf(CorrespondenceBoxFilter filter)
    {
        if (filter.Box is CorrespondenceBox.Cced or CorrespondenceBox.FollowUp)
        {
            var membershipType = filter.Box == CorrespondenceBox.Cced
                ? CorrespondenceMembershipType.Cc
                : CorrespondenceMembershipType.FollowUp;

            var items = _memberships?.Memberships.Values
                .Where(membership =>
                    membership.MembershipType == membershipType &&
                    string.Equals(membership.TenantId, filter.TenantId, StringComparison.Ordinal) &&
                    string.Equals(membership.UserId, filter.HolderUserId, StringComparison.Ordinal))
                .Select(membership => membership.CorrespondenceId)
                .ToHashSet() ?? [];

            return Correspondences.Values
                .Where(correspondence =>
                    string.Equals(correspondence.TenantId, filter.TenantId, StringComparison.Ordinal) &&
                    items.Contains(correspondence.Id) &&
                    filter.Allows(correspondence.Classification));
        }

        return Correspondences.Values
            .Where(correspondence =>
                string.Equals(correspondence.TenantId, filter.TenantId, StringComparison.Ordinal) &&
                string.Equals(correspondence.HolderUserId, filter.HolderUserId, StringComparison.Ordinal) &&
                correspondence.BelongsTo(filter.Box) &&
                filter.Allows(correspondence.Classification));
    }
}
