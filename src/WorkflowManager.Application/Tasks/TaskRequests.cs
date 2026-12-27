using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Idempotency;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The rules that every request of the tasks shares: the tenant of the caller, the
/// caller himself, and the key of the write (D11).
/// </summary>
/// <remarks>
/// The rules live here and in no other place: six requests of the group repeat them
/// otherwise, and a copy of a rule drifts.
/// </remarks>
public abstract record TaskRequestBase : IValidatableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <inheritdoc />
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

        foreach (var failure in ValidateOwn())
        {
            yield return failure;
        }
    }

    /// <summary>
    /// The rules of the request that are its own.
    /// </summary>
    protected abstract IEnumerable<ValidationFailure> ValidateOwn();
}

/// <summary>
/// The rules that every **write** of the tasks shares: the rules of the request and the
/// key of the write (D11).
/// </summary>
public abstract record TaskWriteRequestBase : TaskRequestBase
{
    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    /// <inheritdoc />
    protected override IEnumerable<ValidationFailure> ValidateOwn()
    {
        foreach (var failure in ValidateTheWrite())
        {
            yield return failure;
        }

        foreach (var failure in ValidateOwnOfTheWrite())
        {
            yield return failure;
        }
    }

    /// <summary>
    /// The rules of the write: the key of the write is required, and it is bounded.
    /// </summary>
    private IEnumerable<ValidationFailure> ValidateTheWrite()
    {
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

    /// <summary>
    /// The rules of the write that are its own.
    /// </summary>
    /// <remarks>
    /// A write that has no rule of its own does not write one.
    /// </remarks>
    protected virtual IEnumerable<ValidationFailure> ValidateOwnOfTheWrite() =>
        [];
}
