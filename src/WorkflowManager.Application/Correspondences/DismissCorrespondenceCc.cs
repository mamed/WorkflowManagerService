using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Idempotency;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Leaves the correspondence the caller was copied on (Annex A: <c>Dismiss CC</c>).
/// </summary>
/// <remarks>
/// The rule of the frozen model is short: the caller may dismiss a CC **when the
/// membership exists** — the state of the item does not change, and the item leaves the
/// CCed box of the caller. The membership is removed and not flagged: the movement log is
/// the record of what happened.
/// </remarks>
public sealed record DismissCorrespondenceCcRequest
    : IRequest<DismissCorrespondenceCcResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The item the caller was copied on.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who leaves the item.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>
    /// The key of the write (D11). The contract requires it on every non-GET operation,
    /// and a write without one is refused before it touches anything.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.cc_dismissed";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceDismissCc.Value;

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

/// <summary>Nothing: the item leaves the CCed box of the caller.</summary>
public sealed record DismissCorrespondenceCcResponse;

/// <summary>
/// Leaves the correspondence the caller was copied on.
/// </summary>
public sealed class DismissCorrespondenceCcHandler(
    ICorrespondenceRepository correspondences,
    ICorrespondenceMembershipRepository memberships)
    : IRequestHandler<DismissCorrespondenceCcRequest, DismissCorrespondenceCcResponse>
{
    public async Task<DismissCorrespondenceCcResponse> HandleAsync(
        DismissCorrespondenceCcRequest request,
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

        // The guard of Annex A: the membership has to exist. A caller who was never
        // copied on the item has nothing to leave.
        var membership = await memberships.FindAsync(
            request.CorrespondenceId,
            request.UserId,
            CorrespondenceMembershipType.Cc,
            request.TenantId,
            cancellationToken);

        if (membership is null)
        {
            throw new MembershipRefusedException(
                nameof(request.CorrespondenceId),
                "The caller was not copied on the correspondence.");
        }

        await memberships.RemoveAsync(
            request.CorrespondenceId,
            request.UserId,
            CorrespondenceMembershipType.Cc,
            request.TenantId,
            cancellationToken);

        return new DismissCorrespondenceCcResponse();
    }
}
