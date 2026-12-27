using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Idempotency;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Takes a correspondence back that nobody has read yet (Annex A: <c>Recall</c>).
/// </summary>
/// <remarks>
/// The recall is race-safe: the item goes back to <c>Draft</c> only while it has not
/// been opened once (<c>first_view_at IS NULL</c>), and the store writes the row in one
/// statement — so a read that wins the race and a recall that wins it cannot both
/// happen.
/// <para>
/// Only the officer who sent the item may take it back: the item goes back to him, and
/// the trail of the platform keeps the record of the recall.
/// </para>
/// </remarks>
public sealed record RecallCorrespondenceRequest
    : IRequest<RecallCorrespondenceResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The item that is taken back.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who takes the item back.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>
    /// The key of the write (D11). The contract requires it on every non-GET operation,
    /// and a write without one is refused before it touches anything.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.recalled";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceRecall.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The trail carries no subject and no body: they are the data of the caller, and
    /// Annex E forbids them in the trail.
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["correspondence_id"] = CorrespondenceId.ToString(),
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

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > IdempotencyKeyLimits.MaxLength)
        {
            yield return new ValidationFailure(
                nameof(IdempotencyKey),
                $"A key of idempotency is at most {IdempotencyKeyLimits.MaxLength} characters long.");
        }
    }
}

/// <summary>The item, as it is after the recall.</summary>
public sealed record RecallCorrespondenceResponse(CorrespondenceView Correspondence);

/// <summary>
/// Takes a correspondence back that nobody has read yet.
/// </summary>
public sealed class RecallCorrespondenceHandler(
    ICorrespondenceRepository correspondences,
    ITransferRepository transfers,
    IUnitOfWork unitOfWork,
    IClock clock)
    : IRequestHandler<RecallCorrespondenceRequest, RecallCorrespondenceResponse>
{
    public async Task<RecallCorrespondenceResponse> HandleAsync(
        RecallCorrespondenceRequest request,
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

        var sender = await TheSenderAsync(request, correspondence, cancellationToken);

        if (!string.Equals(sender, request.UserId, StringComparison.Ordinal))
        {
            // The recall takes the item away from the officer it was routed to, so only
            // the officer who sent it may take it back.
            throw new RecallRefusedException(
                nameof(request.UserId),
                "Only the officer who sent the correspondence may take it back.");
        }

        if (!correspondence.IsRecallable)
        {
            throw new RecallRefusedException(
                nameof(request.CorrespondenceId),
                "The correspondence has already been read and cannot be taken back.");
        }

        var command = correspondence.PrepareRecall(sender, clock.UtcNow);

        // The write of the recall joins the transaction of the request: a request that
        // fails after the recall leaves the item exactly as it was.
        await unitOfWork.FlushAsync(cancellationToken);

        if (!await correspondences.TryRecallAsync(command, cancellationToken))
        {
            // The item was read while the recall was on its way: the read won the race,
            // and the recall changes nothing.
            throw new RecallRefusedException(
                nameof(request.CorrespondenceId),
                "The correspondence has been read in the meantime and cannot be taken back.");
        }

        correspondence.ApplyRecall(command);

        return new RecallCorrespondenceResponse(CorrespondenceView.Of(correspondence));
    }

    /// <summary>
    /// The officer who sent the item: the officer the last transfer came from, or the
    /// officer who created the item when it was never transferred.
    /// </summary>
    private async Task<string> TheSenderAsync(
        RecallCorrespondenceRequest request,
        Correspondence correspondence,
        CancellationToken cancellationToken)
    {
        var last = await transfers.LastAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (last is not null &&
            string.Equals(last.ToUserId, correspondence.HolderUserId, StringComparison.Ordinal))
        {
            return last.FromUserId;
        }

        return correspondence.CreatedByUserId;
    }
}
