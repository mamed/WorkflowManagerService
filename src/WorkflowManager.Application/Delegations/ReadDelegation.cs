using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Delegations;

/// <summary>
/// Reads one delegation.
/// </summary>
/// <remarks>
/// Two officers may read a delegation: the one who gave it and the one who received it.
/// A caller who is neither of them is refused, and the refusal says that the permission
/// was denied and nothing else.
/// </remarks>
public sealed record ReadDelegationRequest
    : IRequest<ReadDelegationResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who reads the delegation.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The delegation that is read.</summary>
    public Guid DelegationId { get; init; }

    public string Action => "delegation.read";

    public string ResourceType => "Delegation";

    public string ResourceId => DelegationId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowDelegationRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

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
    }
}

/// <summary>The delegation, as it was read.</summary>
public sealed record ReadDelegationResponse(DelegationView Delegation);

/// <summary>
/// Reads one delegation of the caller.
/// </summary>
public sealed class ReadDelegationHandler(
    IDelegationRepository repository,
    IClock clock)
    : IRequestHandler<ReadDelegationRequest, ReadDelegationResponse>
{
    public async Task<ReadDelegationResponse> HandleAsync(
        ReadDelegationRequest request,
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

        if (!IsOneOfTheTwo(request.UserId, delegation))
        {
            // The delegation belongs to two officers, and the caller is neither of them.
            // The refusal says that the permission was denied and nothing else.
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowDelegationRead.Value,
                "Delegation",
                request.DelegationId.ToString());
        }

        return new ReadDelegationResponse(DelegationView.Of(delegation, clock.UtcNow));
    }

    /// <summary>
    /// Whether the caller is one of the two officers of the delegation.
    /// </summary>
    private static bool IsOneOfTheTwo(string userId, Core.Delegations.Delegation delegation) =>
        string.Equals(delegation.DelegatorUserId, userId, StringComparison.Ordinal) ||
        string.Equals(delegation.DelegateUserId, userId, StringComparison.Ordinal);
}
