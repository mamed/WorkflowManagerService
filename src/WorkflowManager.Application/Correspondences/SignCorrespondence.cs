using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Signs a correspondence (Annex A: <c>PendingSignature | InProgress → PIN Sign</c>).
/// </summary>
/// <remarks>
/// The signature is the work of the platform (D-8): the state machine of Annex A belongs
/// to the platform, and the backend-for-frontend relays.
/// <para>
/// The **PIN** is not the work of the platform: it is the factor of the caller, and the
/// backend-for-frontend owns it (D-24) — the hash of the PIN, the wrong answers and the
/// lock are its own state, and the PIN never leaves it. The route of the platform is
/// reached by the backend-for-frontend alone, and it is called only after the PIN was
/// answered; the route is refused to anybody else by the deployment (the allow-list of
/// the hops of M1-T3).
/// </para>
/// </remarks>
public sealed record SignCorrespondenceRequest
    : IRequest<SignCorrespondenceResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the correspondence belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The correspondence being signed.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who signs the item.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>
    /// The key of the write (D11). The contract requires it on every non-GET operation,
    /// and a write without one is refused before it touches anything.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.signed";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceSign.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record of the request carries no subject and no body: they are the data of the
    /// caller, and Annex E forbids them in the trail. It carries no PIN either — the PIN
    /// never reaches this service.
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
        else if (IdempotencyKey.Length > SubmitCorrespondenceRequest.MaxIdempotencyKeyLength)
        {
            yield return new ValidationFailure(
                nameof(IdempotencyKey),
                $"A key of idempotency is at most {SubmitCorrespondenceRequest.MaxIdempotencyKeyLength} characters long.");
        }
    }
}

/// <summary>The correspondence after the signature.</summary>
public sealed record SignCorrespondenceResponse(CorrespondenceView Correspondence);

/// <summary>
/// Signs a correspondence.
/// </summary>
public sealed class SignCorrespondenceHandler(
    ICorrespondenceRepository repository,
    IClock clock)
    : IRequestHandler<SignCorrespondenceRequest, SignCorrespondenceResponse>
{
    public async Task<SignCorrespondenceResponse> HandleAsync(
        SignCorrespondenceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var correspondence = await repository.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (correspondence is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        correspondence.Sign(request.UserId, clock.UtcNow);

        await repository.SaveAsync(correspondence, cancellationToken);

        return new SignCorrespondenceResponse(CorrespondenceView.Of(correspondence));
    }
}

/// <summary>
/// Signs a correspondence and sends it in one write (Annex A:
/// <c>PendingSignature | InProgress | Signed → Sign &amp; Send</c>).
/// </summary>
/// <remarks>
/// The PIN is asked for **only when the item is not signed yet**: an item that is signed
/// already is sent without one, and the rule is the rule of the caller — the
/// backend-for-frontend owns the PIN (D-24) and it is the one that asks for it.
/// <para>
/// The item that is not signed yet is **signed on the way**: the trail carries the
/// signature and the sending, in that order, and the item goes straight to
/// <c>Sent</c>.
/// </para>
/// </remarks>
public sealed record SignAndSendCorrespondenceRequest
    : IRequest<SignAndSendCorrespondenceResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the correspondence belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The correspondence being signed and sent.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who signs and sends the item.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>
    /// The key of the write (D11). The contract requires it on every non-GET operation,
    /// and a write without one is refused before it touches anything.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.sent";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceSign.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record of the request carries no subject and no body, and no PIN.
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
        else if (IdempotencyKey.Length > SubmitCorrespondenceRequest.MaxIdempotencyKeyLength)
        {
            yield return new ValidationFailure(
                nameof(IdempotencyKey),
                $"A key of idempotency is at most {SubmitCorrespondenceRequest.MaxIdempotencyKeyLength} characters long.");
        }
    }
}

/// <summary>The correspondence after the signature and the sending.</summary>
public sealed record SignAndSendCorrespondenceResponse : ICarriesAuditRecords
{
    /// <summary>
    /// The correspondence, as it is after the signature and the sending.
    /// </summary>
    public CorrespondenceView Correspondence { get; }

    /// <summary>
    /// Whether the item was signed on the way — it was not signed yet when the write
    /// arrived.
    /// </summary>
    public bool SignedOnTheWay { get; }

    /// <summary>
    /// The records the write left besides the record of the request.
    /// </summary>
    /// <remarks>
    /// The item that was not signed yet was **signed on the way**, and the trail carries
    /// the signature before the sending (Annex A). The item that was signed already is
    /// sent, and the trail carries no second signature: an item is signed once.
    /// </remarks>
    public IReadOnlyList<AuditRecord> AdditionalAuditRecords { get; }

    /// <summary>
    /// Builds the answer of the write.
    /// </summary>
    /// <param name="correspondence">The correspondence after the write.</param>
    /// <param name="signedOnTheWay">Whether the item was signed on the way.</param>
    public SignAndSendCorrespondenceResponse(CorrespondenceView correspondence, bool signedOnTheWay)
    {
        ArgumentNullException.ThrowIfNull(correspondence);

        Correspondence = correspondence;
        SignedOnTheWay = signedOnTheWay;

        AdditionalAuditRecords = signedOnTheWay
            ?
            [
                new AuditRecord(
                    "correspondence.signed",
                    new Dictionary<string, string>(StringComparer.Ordinal)),
            ]
            : [];
    }
}

/// <summary>
/// Signs a correspondence and sends it in one write.
/// </summary>
public sealed class SignAndSendCorrespondenceHandler(
    ICorrespondenceRepository repository,
    IClock clock)
    : IRequestHandler<SignAndSendCorrespondenceRequest, SignAndSendCorrespondenceResponse>
{
    public async Task<SignAndSendCorrespondenceResponse> HandleAsync(
        SignAndSendCorrespondenceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var correspondence = await repository.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (correspondence is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        // The item that was not signed yet is signed on the way, and the trail carries the
        // signature before the sending.
        var signedOnTheWay = correspondence.State is not CorrespondenceState.Signed;

        correspondence.SignAndSend(request.UserId, clock.UtcNow);

        await repository.SaveAsync(correspondence, cancellationToken);

        return new SignAndSendCorrespondenceResponse(CorrespondenceView.Of(correspondence), signedOnTheWay);
    }
}
