using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Transfers;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Transfers;

/// <summary>
/// Routes a correspondence to another officer.
/// </summary>
/// <remarks>
/// The routing is the work of the platform (D-8): the state machine of Annex A belongs
/// to the platform, and the backend-for-frontend relays.
/// <para>
/// The kind of the transfer says who the item goes to. The send, the advanced transfer
/// and the direct send name the officer; the send to the manager asks the directory for
/// the manager of the officer who holds the item; and the send back asks the table of
/// the transfers for the officer the item came from — an item that was never transferred
/// has nobody to go back to, and the request is refused with a
/// <c>422 VALIDATION_ERROR</c>.
/// </para>
/// </remarks>
public sealed record TransferCorrespondenceRequest
    : IRequest<TransferCorrespondenceResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The item that is routed.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who routes the item.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The kind of the transfer.</summary>
    public TransferKind Kind { get; init; }

    /// <summary>
    /// The officer the item goes to, for the kinds that name one.
    /// </summary>
    /// <remarks>
    /// The send to the manager and the send back do not use it: the first asks the
    /// directory and the second asks the table of the transfers.
    /// </remarks>
    public string? ToUserId { get; init; }

    /// <summary>The reason of the transfer, when the officer wrote one.</summary>
    public string? Reason { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.transferred";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceTransfer.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The trail carries the kind of the transfer and the moment. The reason of the
    /// officer is his own text, and it stays with the transfer and not in the trail.
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["transfer_kind"] = Kind.ToWire(),
            ["to_user_id"] = ToUserId ?? string.Empty,
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        // The kinds that name the officer are the ones that need one.
        if (Kind is TransferKind.Send or TransferKind.AdvancedTransfer or TransferKind.DirectSend &&
            string.IsNullOrWhiteSpace(ToUserId))
        {
            yield return new ValidationFailure(nameof(ToUserId), "The officer the item goes to is required.");
        }
        else if (ToUserId is { Length: > 128 })
        {
            yield return new ValidationFailure(nameof(ToUserId), "The identifier of the officer is at most 128 characters long.");
        }

        if (Reason is { Length: > 500 })
        {
            yield return new ValidationFailure(nameof(Reason), "The reason is at most 500 characters long.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > 128)
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is at most 128 characters long.");
        }
    }
}

/// <summary>The item, as it is after the routing.</summary>
public sealed record TransferCorrespondenceResponse(CorrespondenceView Correspondence, TransferView Transfer);

/// <summary>
/// Routes a correspondence to another officer.
/// </summary>
public sealed class TransferCorrespondenceHandler(
    ICorrespondenceRepository correspondences,
    ITransferRepository transfers,
    IDirectoryReader directory,
    IClock clock)
    : IRequestHandler<TransferCorrespondenceRequest, TransferCorrespondenceResponse>
{
    public async Task<TransferCorrespondenceResponse> HandleAsync(
        TransferCorrespondenceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var correspondence = await correspondences.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (correspondence is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        var target = await TheTargetAsync(request, correspondence, cancellationToken);

        Transfer transfer;

        try
        {
            transfer = Transfer.Create(
                Guid.NewGuid(),
                request.TenantId,
                request.CorrespondenceId,
                request.Kind,
                correspondence.HolderUserId,
                target,
                request.Reason,
                clock.UtcNow);
        }
        catch (ArgumentException mismatch)
        {
            throw new ValidationException(
            [
                new ValidationFailure(nameof(request.ToUserId), mismatch.Message),
            ]);
        }

        // The item moves first, and the transfer is written with it: the unit of work
        // commits the two together, so an item that is with an officer and a transfer
        // that says nothing are never seen apart.
        correspondence.TransferTo(target, clock.UtcNow);

        await correspondences.SaveAsync(correspondence, cancellationToken);

        await transfers.AddAsync(transfer, cancellationToken);

        return new TransferCorrespondenceResponse(
            CorrespondenceView.Of(correspondence),
            TransferView.Of(transfer));
    }

    /// <summary>
    /// The officer the item goes to, according to the kind of the transfer.
    /// </summary>
    private async Task<string> TheTargetAsync(
        TransferCorrespondenceRequest request,
        Correspondence correspondence,
        CancellationToken cancellationToken)
    {
        switch (request.Kind)
        {
            case TransferKind.ToManager:
            {
                var holder = await directory.FindUserAsync(
                    request.TenantId,
                    correspondence.HolderUserId,
                    cancellationToken);

                if (holder is null || string.IsNullOrWhiteSpace(holder.ManagerOf))
                {
                    // The directory knows no manager of the holder: the item cannot go
                    // anywhere, and the request says so instead of choosing a recipient
                    // silently.
                    throw new RoutingRefusedException(
                        nameof(request.ToUserId),
                        "The directory knows no manager of the officer who holds the correspondence.");
                }

                return holder.ManagerOf;
            }

            case TransferKind.SendBack:
            {
                var last = await transfers.LastAsync(
                    request.CorrespondenceId,
                    request.TenantId,
                    cancellationToken);

                if (last is null || !string.Equals(last.ToUserId, correspondence.HolderUserId, StringComparison.Ordinal))
                {
                    // There is no transfer to send back: the item was never routed, or it
                    // came to its holder in another way.
                    throw new RoutingRefusedException(
                        nameof(request.ToUserId),
                        "There is no transfer to send back.");
                }

                return last.FromUserId;
            }

            case TransferKind.DirectSend when correspondence.RequiresSignature:
                // An item that leaves the organisation is signed before it goes, and a
                // direct send skips the signature: the request is refused.
                throw new RoutingRefusedException(
                    nameof(request.Kind),
                    "A correspondence that leaves the organisation is signed before it is sent.");

            default:
                return request.ToUserId?.Trim() ?? string.Empty;
        }
    }
}

/// <summary>The transfer, as the contract of the CMS carries it.</summary>
public sealed record TransferView(
    Guid Id,
    string Kind,
    string FromUserId,
    string ToUserId,
    string? Reason,
    DateTimeOffset CreatedAtUtc)
{
    /// <summary>The transfer of the item.</summary>
    public static TransferView Of(Transfer transfer) =>
        new(
            transfer.Id,
            transfer.Kind.ToWire(),
            transfer.FromUserId,
            transfer.ToUserId,
            transfer.Reason,
            transfer.CreatedAtUtc);
}
