using WorkflowManager.Core.Transfers;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the transfers of the correspondences of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System: the platform stores it
/// and serves it. The store never commits: the unit of work commits the whole request
/// in one transaction, so the transfer and the movement of the item land together.
/// </remarks>
public interface ITransferRepository
{
    /// <summary>
    /// The transfers of an item, newest first.
    /// </summary>
    Task<IReadOnlyList<Transfer>> ListAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// The last transfer of an item, and nothing when the item was never transferred.
    /// </summary>
    /// <remarks>
    /// The send back is built on it: an officer sends an item back to the officer the
    /// last transfer came from, and an item that was never transferred has nobody to go
    /// back to.
    /// </remarks>
    Task<Transfer?> LastAsync(
        Guid correspondenceId,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a transfer. The unit of work commits it.
    /// </summary>
    Task AddAsync(Transfer transfer, CancellationToken cancellationToken);
}
