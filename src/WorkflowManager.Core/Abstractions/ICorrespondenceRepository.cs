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
}
