using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the memberships of the callers in the boxes that need one of their own: the
/// CCed box and the Follow Up box.
/// </summary>
/// <remarks>
/// The rows are tables of the Correspondence Management System that the platform stores
/// and serves — the frozen model of Annex B names no table of the membership, and the
/// gap is written down in the ledger of the CMS (D-22).
/// <para>
/// The store never commits: the unit of work commits the whole request in one
/// transaction, so the membership and the record of its movement land together.
/// </para>
/// </remarks>
public interface ICorrespondenceMembershipRepository
{
    /// <summary>
    /// The membership of the officer in the box of that item, or nothing when there is
    /// none.
    /// </summary>
    Task<CorrespondenceMembership?> FindAsync(
        Guid correspondenceId,
        string userId,
        CorrespondenceMembershipType membershipType,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a membership. The unit of work commits it.
    /// </summary>
    Task AddAsync(CorrespondenceMembership membership, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a membership, and answers whether it was there.
    /// </summary>
    /// <remarks>
    /// The membership is removed and not flagged: the movement log is the record of what
    /// happened, and it carries the removal.
    /// </remarks>
    Task<bool> RemoveAsync(
        Guid correspondenceId,
        string userId,
        CorrespondenceMembershipType membershipType,
        string tenantId,
        CancellationToken cancellationToken);
}
