using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Idempotency;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Hides an item of the caller, or gives it back (Annex A: <c>Hide / Restore</c>).
/// </summary>
/// <remarks>
/// The hidden box is a **flag** and not a state: the state of the item does not change,
/// and the item leaves the boxes of its holder for the hidden one until it is restored by
/// hand or by the round that gives the items back whose moment has passed.
/// <para>
/// The item belongs to its holder, so the holder is the one who hides it and the one who
/// gives it back — and not the officer the item was copied on and not the one who watches
/// it. The hidden box is a box of the holder, like the drafts and the inbox.
/// </para>
/// </remarks>
public sealed record HideCorrespondenceRequest
    : IRequest<HideCorrespondenceResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The item that is hidden, or that is given back.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who hides the item.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>Whether the item is hidden.</summary>
    public bool Hidden { get; init; }

    /// <summary>
    /// When the item comes back by itself, when it may.
    /// </summary>
    /// <remarks>
    /// The moment is optional: an item that is hidden without a moment stays hidden until
    /// it is restored by hand. A moment that has passed is a mistake of the caller, and
    /// the request is refused rather than hidden and restored at once.
    /// </remarks>
    public DateTimeOffset? HiddenUntilUtc { get; init; }

    /// <summary>
    /// The key of the write (D11). The contract requires it on every non-GET operation,
    /// and a write without one is refused before it touches anything.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    /// <summary>The name of the act, as the trail of the platform carries it.</summary>
    public string Action => Hidden ? "correspondence.hidden" : "correspondence.restored";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceHide.Value;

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
            ["hidden"] = Hidden ? "true" : "false",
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

/// <summary>The item, after the flag went up or came down.</summary>
public sealed record HideCorrespondenceResponse(CorrespondenceView Correspondence);

/// <summary>
/// Hides an item of the caller, or gives it back.
/// </summary>
public sealed class HideCorrespondenceHandler(
    ICorrespondenceRepository correspondences,
    IClock clock)
    : IRequestHandler<HideCorrespondenceRequest, HideCorrespondenceResponse>
{
    public async Task<HideCorrespondenceResponse> HandleAsync(
        HideCorrespondenceRequest request,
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

        if (!string.Equals(correspondence.HolderUserId, request.UserId, StringComparison.Ordinal))
        {
            // The hidden box is a box of the holder of the item: the officer the item was
            // copied on and the one who watches it do not hide it.
            throw new MembershipRefusedException(
                nameof(request.UserId),
                "Only the holder of the correspondence may hide it.");
        }

        var now = clock.UtcNow;

        if (request.Hidden)
        {
            if (request.HiddenUntilUtc is { } until && until <= now)
            {
                throw new HiddenRefusedException(
                    nameof(request.HiddenUntilUtc),
                    "The moment of the return of the item is in the past.");
            }

            correspondence.Hide(request.HiddenUntilUtc, now);
        }
        else
        {
            correspondence.Show(now);
        }

        await correspondences.SaveAsync(correspondence, cancellationToken);

        return new HideCorrespondenceResponse(CorrespondenceView.Of(correspondence));
    }
}
