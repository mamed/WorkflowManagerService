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
    /// The number of items the box of the caller holds.
    /// </summary>
    /// <remarks>
    /// The count is the count of the caller: an item of a level the caller may not see is
    /// not counted, and a hidden item is counted in the hidden box only.
    /// </remarks>
    Task<int> CountInBoxAsync(CorrespondenceBoxFilter filter, CancellationToken cancellationToken);

    /// <summary>
    /// A page of the items of the box of the caller, newest first, and the number of items
    /// the box holds.
    /// </summary>
    Task<CorrespondenceBoxPage> PageInBoxAsync(
        CorrespondenceBoxFilter filter,
        PageRequest page,
        CancellationToken cancellationToken);
}
