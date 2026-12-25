using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the links between the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction, so the link and the record of its movement land together.
/// </remarks>
public interface ICorrespondenceLinkRepository
{
    /// <summary>
    /// The link between two items, or nothing when there is none.
    /// </summary>
    Task<CorrespondenceLink?> FindAsync(
        Guid correspondenceId,
        Guid linkedCorrespondenceId,
        CorrespondenceLinkType linkType,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// The links of an item, from either side, newest first.
    /// </summary>
    /// <remarks>
    /// The list matches the row on the item **or** on the item it points at, which is
    /// what makes a link between two items of the same matter visible from both of them.
    /// </remarks>
    Task<IReadOnlyList<CorrespondenceLink>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CorrespondenceLinkType? linkType,
        CancellationToken cancellationToken);

    /// <summary>
    /// The links that leave an item, and nothing else.
    /// </summary>
    /// <remarks>
    /// The chain of the answers is built on them: an item may not answer itself through a
    /// chain of replies, and the chain is walked from the item the link points at.
    /// </remarks>
    Task<IReadOnlyList<CorrespondenceLink>> OutgoingAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a link. The unit of work commits it.
    /// </summary>
    Task AddAsync(CorrespondenceLink link, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a link, and answers whether it was there.
    /// </summary>
    /// <remarks>
    /// The link is removed and not flagged: the movement log is the record of what
    /// happened, and it carries the removal.
    /// </remarks>
    Task<bool> RemoveAsync(Guid id, string tenantId, CancellationToken cancellationToken);
}
