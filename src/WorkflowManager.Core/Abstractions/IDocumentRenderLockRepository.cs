using WorkflowManager.Core.DocumentTemplates;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Holds the lock of a document that is rendered (A-18).
/// </summary>
/// <remarks>
/// The lock is a row of its own and not a column of the record of the rendering: the
/// records are append-only, and the lock of a document is the lock of its last
/// rendering. A row of its own lets the claim be **one statement**, so two officers who
/// render the same document at the same moment never both believe that they hold the
/// lock.
/// </remarks>
public interface IDocumentRenderLockRepository
{
    /// <summary>
    /// Claims the lock of the document, or refuses the claim.
    /// </summary>
    /// <remarks>
    /// The claim succeeds when nobody holds the lock, when the officer that holds it is
    /// the one that claims it again, or when the lock that is held is over. A claim
    /// that is refused changes no row.
    /// </remarks>
    /// <returns>
    /// The lock that is held after the claim, or nothing when the claim was refused.
    /// </returns>
    Task<DocumentRenderLock?> TryClaimAsync(
        DocumentRenderLockClaim claim,
        CancellationToken cancellationToken);

    /// <summary>
    /// The lock of the document, or nothing when the document was never rendered.
    /// </summary>
    Task<DocumentRenderLock?> FindAsync(
        string tenantId,
        string documentId,
        CancellationToken cancellationToken);
}
