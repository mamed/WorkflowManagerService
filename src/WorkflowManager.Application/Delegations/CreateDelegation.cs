using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Delegations;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Delegations;

/// <summary>
/// Creates a delegation of the caller to another officer, over a window of time.
/// </summary>
/// <remarks>
/// A delegation is a <strong>capability</strong> and not an ownership: the items stay
/// with their holders, and the delegate acts in the name of the delegating user only
/// where the delegation says so (Annex B, Annex C).
/// <para>
/// Two rules shape the delegation. A user may not delegate to himself, and a delegate
/// may not delegate again: the delegation is not transitive, and a chain of delegates
/// would be a chain nobody gave.
/// </para>
/// </remarks>
public sealed record CreateDelegationRequest
    : IRequest<CreateDelegationResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller, who is the officer who delegates.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The officer who acts in the place of the delegating user.</summary>
    public string DelegateUserId { get; init; } = string.Empty;

    /// <summary>The moment the delegation starts to be evaluated.</summary>
    public DateTimeOffset StartsAtUtc { get; init; }

    /// <summary>The moment the delegation stops being evaluated.</summary>
    public DateTimeOffset EndsAtUtc { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "delegation.created";

    public string ResourceType => "Delegation";

    /// <summary>
    /// The delegation is about a pair of officers, and it has no identity of its own
    /// before it is written: the delegate is what the request names.
    /// </summary>
    public string ResourceId => DelegateUserId;

    public string RequiredPermission => PermissionKey.WorkflowDelegationManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request asked for, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says who delegated to whom and over which window. It carries no free
    /// text: the trail of the platform holds no text of the caller (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["delegate_user_id"] = DelegateUserId,
            ["starts_at_utc"] = StartsAtUtc.ToString("O"),
            ["ends_at_utc"] = EndsAtUtc.ToString("O"),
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

        if (string.IsNullOrWhiteSpace(DelegateUserId))
        {
            yield return new ValidationFailure(
                nameof(DelegateUserId),
                "The officer the delegation is given to is required.");
        }
        else if (DelegateUserId.Length > 128)
        {
            yield return new ValidationFailure(
                nameof(DelegateUserId),
                "The identifier of the officer is at most 128 characters long.");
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

/// <summary>The delegation, as it was created.</summary>
public sealed record CreateDelegationResponse(DelegationView Delegation);

/// <summary>
/// Creates a delegation of the caller to another officer.
/// </summary>
public sealed class CreateDelegationHandler(
    IDelegationRepository repository,
    IClock clock)
    : IRequestHandler<CreateDelegationRequest, CreateDelegationResponse>
{
    public async Task<CreateDelegationResponse> HandleAsync(
        CreateDelegationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = clock.UtcNow;

        await EnsureNotADelegateAsync(request, now, cancellationToken);

        Delegation delegation;

        try
        {
            delegation = Delegation.Create(
                Guid.NewGuid(),
                request.TenantId,
                request.UserId,
                request.DelegateUserId,
                request.StartsAtUtc,
                request.EndsAtUtc,
                now);
        }
        catch (ArgumentException refused)
        {
            // The domain refuses a delegation to oneself and a window that ends before it
            // starts. The refusal is a rule of the domain and not a payload that cannot
            // be read, so it is a 422.
            throw new DelegationRefusedException(nameof(request.DelegateUserId), refused.Message);
        }

        await repository.AddAsync(delegation, cancellationToken);

        return new CreateDelegationResponse(DelegationView.Of(delegation, now));
    }

    /// <summary>
    /// Refuses a caller who acts as a delegate from delegating again.
    /// </summary>
    /// <remarks>
    /// The delegation is not transitive: a delegate who delegates again would lend rights
    /// he was lent, and the chain of delegates would be a chain nobody gave.
    /// </remarks>
    private async Task EnsureNotADelegateAsync(
        CreateDelegationRequest request,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var received = await repository.ListActiveForDelegateAsync(
            request.UserId,
            request.TenantId,
            now,
            cancellationToken);

        if (!DelegationEvaluator.MayDelegateAgain(received.Count > 0))
        {
            throw new DelegationRefusedException(
                nameof(request.DelegateUserId),
                DelegationEvaluator.ReDelegationRefusal);
        }
    }
}
