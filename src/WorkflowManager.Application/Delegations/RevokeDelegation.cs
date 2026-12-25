using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Delegations;

/// <summary>
/// Revokes a delegation: it stops being evaluated at once.
/// </summary>
/// <remarks>
/// The revocation is **immediate** and it moves nothing: the items that were delegated
/// stay with their holders. Only the officer who gave the delegation may revoke it.
/// </remarks>
public sealed record RevokeDelegationRequest
    : IRequest<RevokeDelegationResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller, who is the officer who gave the delegation.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The delegation that is revoked.</summary>
    public Guid DelegationId { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "delegation.revoked";

    public string ResourceType => "Delegation";

    public string ResourceId => DelegationId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDelegationManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request asked for, in a form that is safe to keep.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["delegation_id"] = DelegationId.ToString(),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        if (DelegationId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(DelegationId), "A delegation is required.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > 128)
        {
            yield return new ValidationFailure(
                nameof(IdempotencyKey),
                "A key of idempotency is at most 128 characters long.");
        }
    }
}

/// <summary>The revocation of a delegation.</summary>
public sealed record RevokeDelegationResponse(DelegationView Delegation);

/// <summary>
/// Revokes a delegation of the caller.
/// </summary>
public sealed class RevokeDelegationHandler(
    IDelegationRepository repository,
    IClock clock)
    : IRequestHandler<RevokeDelegationRequest, RevokeDelegationResponse>
{
    public async Task<RevokeDelegationResponse> HandleAsync(
        RevokeDelegationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var delegation = await repository.FindAsync(
            request.DelegationId,
            request.TenantId,
            cancellationToken);

        if (delegation is null)
        {
            throw new ResourceNotFoundException(
                $"The delegation '{request.DelegationId}' is not there.");
        }

        if (!string.Equals(delegation.DelegatorUserId, request.UserId, StringComparison.Ordinal))
        {
            // Only the officer who gave the delegation may take it back. The delegate may
            // not revoke it, and the refusal says that the permission was denied and
            // nothing else.
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowDelegationManage.Value,
                "Delegation",
                request.DelegationId.ToString());
        }

        var now = clock.UtcNow;

        if (delegation.IsRevoked)
        {
            // The delegation is revoked already: the state of it forbids the write, and
            // the answer says that the state is the problem.
            throw new DomainConflictException("The delegation is revoked already.");
        }

        delegation.Revoke(now);

        await repository.SaveAsync(delegation, cancellationToken);

        return new RevokeDelegationResponse(DelegationView.Of(delegation, now));
    }
}
