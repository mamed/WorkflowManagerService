using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Transfers;

namespace WorkflowManager.Application.Transfers;

/// <summary>
/// The officer an item goes to, according to the kind of the transfer.
/// </summary>
/// <remarks>
/// The kind of the transfer says who the item goes to. The send, the advanced transfer
/// and the direct send name the officer; the send to the manager asks the directory for
/// the manager of the officer who holds the item; and the send back asks the table of
/// the transfers for the officer the item came from — an item that was never transferred
/// has nobody to go back to, and the request is refused with a
/// <c>422 VALIDATION_ERROR</c>.
/// <para>
/// The resolver is shared by the two ways an item is routed: the officer who holds it,
/// and the delegate who acts in the name of the officer who delegated to him. A rule of
/// the routing is the same rule whoever asks.
/// </para>
/// </remarks>
public sealed class TransferTargetResolver(
    ITransferRepository transfers,
    IDirectoryReader directory)
{
    /// <summary>
    /// The officer the item goes to.
    /// </summary>
    /// <param name="kind">The kind of the transfer.</param>
    /// <param name="toUserId">The officer the request names, for the kinds that name one.</param>
    /// <param name="correspondence">The item that is routed.</param>
    /// <param name="tenantId">The tenant the item belongs to.</param>
    /// <param name="cancellationToken">The token of the call.</param>
    /// <returns>The identifier of the officer the item goes to.</returns>
    /// <exception cref="RoutingRefusedException">
    /// The kind of the transfer cannot name an officer.
    /// </exception>
    public async Task<string> ResolveAsync(
        TransferKind kind,
        string? toUserId,
        Correspondence correspondence,
        string tenantId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(correspondence);

        switch (kind)
        {
            case TransferKind.ToManager:
                {
                    var holder = await directory.FindUserAsync(
                        tenantId,
                        correspondence.HolderUserId,
                        cancellationToken);

                    if (holder is null || string.IsNullOrWhiteSpace(holder.ManagerOf))
                    {
                        // The directory knows no manager of the holder: the item cannot go
                        // anywhere, and the request says so instead of choosing a recipient
                        // silently.
                        throw new RoutingRefusedException(
                            nameof(TransferCorrespondenceRequest.ToUserId),
                            "The directory knows no manager of the officer who holds the correspondence.");
                    }

                    return holder.ManagerOf;
                }

            case TransferKind.SendBack:
                {
                    var last = await transfers.LastAsync(
                        correspondence.Id,
                        tenantId,
                        cancellationToken);

                    if (last is null || !string.Equals(last.ToUserId, correspondence.HolderUserId, StringComparison.Ordinal))
                    {
                        // There is no transfer to send back: the item was never routed, or it
                        // came to its holder in another way.
                        throw new RoutingRefusedException(
                            nameof(TransferCorrespondenceRequest.ToUserId),
                            "There is no transfer to send back.");
                    }

                    return last.FromUserId;
                }

            case TransferKind.DirectSend when correspondence.RequiresSignature:
                // An item that leaves the organisation is signed before it goes, and a
                // direct send skips the signature: the request is refused.
                throw new RoutingRefusedException(
                    nameof(TransferCorrespondenceRequest.Kind),
                    "A correspondence that leaves the organisation is signed before it is sent.");

            default:
                return toUserId?.Trim() ?? string.Empty;
        }
    }
}
