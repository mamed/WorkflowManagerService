using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the CMS: the platform stores it and serves it, and the names
/// of the tables of the CMS are written down in the CMS itself. The store never commits:
/// the unit of work commits the whole request in one transaction, so the item and the
/// record of its movement land together.
/// </remarks>
public interface ICorrespondenceRepository
{
    /// <summary>
    /// The item of the tenant, or nothing when the tenant does not hold it.
    /// </summary>
    Task<Correspondence?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// The item of the tenant that carries the placeholder, or nothing.
    /// </summary>
    /// <remarks>
    /// The placeholder is what makes the submit of a draft idempotent: the same
    /// placeholder always yields the same number of the sequence.
    /// </remarks>
    Task<Correspondence?> FindByPlaceholderAsync(
        Guid draftPlaceholder,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// The levels of the items of the tenant, by their identity.
    /// </summary>
    /// <remarks>
    /// The level of a link is computed at read time as the higher of the level of the two
    /// items it joins (§4.5), and the items of a page of links are read in one query
    /// instead of one query each.
    /// </remarks>
    Task<IReadOnlyDictionary<Guid, CorrespondenceClassification>> ClassificationsAsync(
        IReadOnlyCollection<Guid> ids,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes the item. The unit of work commits it.
    /// </summary>
    Task AddAsync(Correspondence correspondence, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the changes of an item that was read before.
    /// </summary>
    /// <remarks>
    /// The item that was read is tracked, so the changes of the aggregate are written on
    /// the row when the unit of work commits.
    /// </remarks>
    Task SaveAsync(Correspondence correspondence, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the item back, if the row still holds what the command expects.
    /// </summary>
    /// <remarks>
    /// The row is written in one statement and only when it still holds the version, the
    /// state, the holder and the absence of a first view that the command expects: a
    /// recall that lost the race against a read changes no row and says so.
    /// </remarks>
    /// <returns>Whether the item was taken back.</returns>
    Task<bool> TryRecallAsync(CorrespondenceRecallCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Records the opening of the item by its holder, if it was not opened yet.
    /// </summary>
    /// <remarks>
    /// The row is written in one statement and only when the item is still with the
    /// reader and was not opened yet, so the opening of an item and the recall of the
    /// same item cannot both happen.
    /// </remarks>
    /// <returns>Whether the opening was recorded.</returns>
    Task<bool> TryMarkFirstViewAsync(
        Guid id,
        string tenantId,
        string readerUserId,
        DateTimeOffset atUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// The number of items the box of the caller holds.
    /// </summary>
    /// <remarks>
    /// The count is the count of the caller: an item of a level the caller may not see is
    /// not counted, and a hidden item is counted in the hidden box only.
    /// </remarks>
    Task<int> CountInBoxAsync(CorrespondenceBoxFilter filter, CancellationToken cancellationToken);

    /// <summary>
    /// The number of the items the caller created and sent, day by day, over a period.
    /// </summary>
    /// <remarks>
    /// The two numbers are the two facts the platform holds about a day: the items that
    /// were **created** on it, and the items that **left the office** on it. The period
    /// is the one of the caller, and the days of the period that hold nothing are not in
    /// the answer — the caller of the dashboard fills them in.
    /// <para>
    /// The count is the count of the caller: an item of a level the caller may not see is
    /// not counted (§4.5).
    /// </para>
    /// </remarks>
    /// <param name="filter">The caller whose days are counted.</param>
    /// <param name="fromDay">The first day of the period.</param>
    /// <param name="toDay">The day after the last day of the period.</param>
    /// <param name="cancellationToken">The token of the request.</param>
    Task<IReadOnlyList<CorrespondenceDayCount>> CountDaysAsync(
        CorrespondenceDashboardFilter filter,
        DateOnly fromDay,
        DateOnly toDay,
        CancellationToken cancellationToken);

    /// <summary>
    /// The items that are hidden and whose moment of return has passed.
    /// </summary>
    /// <remarks>
    /// The round that gives the hidden items back reads the items of every tenant at
    /// once: the hidden box is a flag of the item, and a flag that waits for a moment is
    /// given back by the round and not by a request of a caller.
    /// </remarks>
    /// <param name="now">The moment of the round.</param>
    /// <param name="batchSize">How many items one round looks at.</param>
    /// <param name="cancellationToken">The token of the round.</param>
    Task<IReadOnlyList<Correspondence>> ListHiddenExpiredAsync(
        DateTimeOffset now,
        int batchSize,
        CancellationToken cancellationToken);

    /// <summary>
    /// A page of the items of the box of the caller, newest first, and the number of items
    /// the box holds.
    /// </summary>
    Task<CorrespondenceBoxPage> PageInBoxAsync(
        CorrespondenceBoxFilter filter,
        PageRequest page,
        CancellationToken cancellationToken);
}
