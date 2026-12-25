using WorkflowManager.Core.Notes;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the notes of the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the CMS: the platform stores it and serves it, and the names
/// of the tables of the CMS are written down in the CMS itself. The store never commits:
/// the unit of work commits the whole request in one transaction, so the note and the
/// record of its writing land together.
/// </remarks>
public interface INoteRepository
{
    /// <summary>
    /// The notes of the item, the newest first.
    /// </summary>
    /// <remarks>
    /// The item of another tenant has no notes here: the tenant is the boundary of every
    /// list of the platform.
    /// </remarks>
    Task<IReadOnlyList<Note>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes the note. The unit of work commits it.
    /// </summary>
    Task AddAsync(Note note, CancellationToken cancellationToken);
}
