using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Idempotency;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Puts the correspondence in the Follow Up box of the caller (Annex A:
/// <c>Follow Up</c>).
/// </summary>
/// <remarks>
/// The rule of the frozen model is short: the **holder** of the item may watch it, and
/// the state of the item does not change — the item is in the Follow Up box of the
/// caller, and it stays there after it leaves his hands.
/// </remarks>
public sealed record SetCorrespondenceFollowUpRequest
    : IRequest<SetCorrespondenceFollowUpResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The item the caller watches.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who watches the item.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>
    /// The key of the write (D11). The contract requires it on every non-GET operation,
    /// and a write without one is refused before it touches anything.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.followup_set";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceFollowUp.Value;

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

/// <summary>Nothing: the item is in the Follow Up box of the caller.</summary>
public sealed record SetCorrespondenceFollowUpResponse;

/// <summary>
/// Puts the correspondence in the Follow Up box of the caller.
/// </summary>
public sealed class SetCorrespondenceFollowUpHandler(
    ICorrespondenceRepository correspondences,
    ICorrespondenceMembershipRepository memberships,
    IClock clock)
    : IRequestHandler<SetCorrespondenceFollowUpRequest, SetCorrespondenceFollowUpResponse>
{
    public async Task<SetCorrespondenceFollowUpResponse> HandleAsync(
        SetCorrespondenceFollowUpRequest request,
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
            // The rule of Annex A: the holder of the item is the one who watches it.
            throw new MembershipRefusedException(
                nameof(request.UserId),
                "Only the holder of the correspondence may watch it.");
        }

        var membership = await memberships.FindAsync(
            request.CorrespondenceId,
            request.UserId,
            CorrespondenceMembershipType.FollowUp,
            request.TenantId,
            cancellationToken);

        if (membership is null)
        {
            await memberships.AddAsync(
                CorrespondenceMembership.Create(
                    Guid.NewGuid(),
                    request.TenantId,
                    request.CorrespondenceId,
                    request.UserId,
                    CorrespondenceMembershipType.FollowUp,
                    clock.UtcNow),
                cancellationToken);
        }

        return new SetCorrespondenceFollowUpResponse();
    }
}
