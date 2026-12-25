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
public sealed class AllocateReferenceNumberHandler(
    IReferenceNumberAllocator allocator,
    IUnitOfWork unitOfWork)
    : IRequestHandler<AllocateReferenceNumberRequest, AllocateReferenceNumberResponse>
{
    public async Task<AllocateReferenceNumberResponse> HandleAsync(
        AllocateReferenceNumberRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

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

        return new AllocateReferenceNumberResponse(
            allocation.CorrespondenceId,
            allocation.RefNumber,
            allocation.DraftPlaceholder,
            allocation.SequenceName,
            allocation.AllocatedAtUtc);
    }
}
