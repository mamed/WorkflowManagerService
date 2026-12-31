using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.ReferenceNumbers;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.ReferenceNumbers;

/// <summary>
/// Allocates the final reference number of a correspondence (D1 of the CMS).
/// </summary>
/// <remarks>
/// The number is allocated once, on submit: the draft carries a placeholder that never
/// burned a number of the sequence, and this request turns it into the final
/// <c>DGS/...</c> reference. The same placeholder always yields the same number, so a
/// submit that is retried cannot burn a second one.
/// </remarks>
public sealed record AllocateReferenceNumberRequest
    : IRequest<AllocateReferenceNumberResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the correspondence belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The correspondence being submitted.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The non-sequence placeholder the draft carried.</summary>
    public Guid DraftPlaceholder { get; init; }

    /// <summary>
    /// The key of the write (D11). The contract requires it on every non-GET operation,
    /// and a write without one is refused before it touches anything.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "ReferenceNumber.Allocate";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowReferenceNumberAllocate.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep: the placeholder the
    /// draft carried and not the number itself, which the trail of the platform carries
    /// in the record of the request.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["draft_placeholder"] = DraftPlaceholder.ToString(),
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

        if (DraftPlaceholder == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(DraftPlaceholder), "The placeholder of the draft is required.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            // The key of the write is what makes a repeated submit safe, so a write
            // without one is refused before it touches anything.
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > MaxIdempotencyKeyLength)
        {
            yield return new ValidationFailure(
                nameof(IdempotencyKey),
                $"A key of idempotency is at most {MaxIdempotencyKeyLength} characters long.");
        }
    }

    /// <summary>The longest key of idempotency the contract accepts.</summary>
    public const int MaxIdempotencyKeyLength = 128;
}

/// <summary>The reference number that was allocated, as the contract of the CMS carries it.</summary>
public sealed record AllocateReferenceNumberResponse(
    Guid CorrespondenceId,
    string RefNumber,
    Guid DraftPlaceholder,
    string SequenceName,
    DateTimeOffset AllocatedAtUtc);

/// <summary>
/// Hands the reference number of a correspondence to the allocator of the platform.
/// </summary>
/// <remarks>
/// The request is deduplicated twice. The request-level deduplication (the key of the
/// write, scoped to the tenant, retained for seven days) answers a request that is
/// retried with the allocation that was made the first time, and it burns no number of
/// the sequence. Underneath it, the placeholder claim is the business-level guarantee:
/// the same placeholder always yields the same number, whatever the key of the request
/// was. The two agree, because the request-level row is written in the transaction of the
/// allocation it remembers.
/// </remarks>
public sealed class AllocateReferenceNumberHandler(
    IReferenceNumberAllocator allocator,
    IRefNumberIdempotencyStore idempotency,
    IClock clock,
    IUnitOfWork unitOfWork)
    : IRequestHandler<AllocateReferenceNumberRequest, AllocateReferenceNumberResponse>
{
    public async Task<AllocateReferenceNumberResponse> HandleAsync(
        AllocateReferenceNumberRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = clock.UtcNow;

        // The request-level deduplication: a request that is retried - the same tenant and
        // the same key - answers with the allocation that was made the first time, and no
        // second number of the sequence is burned. The check is made before the
        // transaction is opened, so a replayed request writes nothing at all.
        var replay = await idempotency.TryReplayAsync(
            request.TenantId,
            request.IdempotencyKey,
            now,
            cancellationToken);

        if (replay is not null)
        {
            return ToResponse(replay);
        }

        // The transaction of the request is opened before the allocation: the claim of
        // the placeholder and the number of the sequence are written together, or not at
        // all. A number that was taken and not written would be burned for nothing.
        await unitOfWork.FlushAsync(cancellationToken);

        var allocation = await allocator.AllocateAsync(
            new ReferenceNumberAllocationCommand(
                request.TenantId,
                request.CorrespondenceId,
                request.DraftPlaceholder,
                ReferenceNumberFormat.DefaultSequenceName),
            cancellationToken);

        // The allocation is remembered for the key of the request, in the transaction of
        // the request, so a retry answers with it and the two deduplication layers agree.
        await idempotency.RecordAsync(
            request.TenantId,
            request.IdempotencyKey,
            allocation,
            now,
            cancellationToken);

        return ToResponse(allocation);
    }

    private static AllocateReferenceNumberResponse ToResponse(ReferenceNumberAllocation allocation) =>
        new(
            allocation.CorrespondenceId,
            allocation.RefNumber,
            allocation.DraftPlaceholder,
            allocation.SequenceName,
            allocation.AllocatedAtUtc);
}
