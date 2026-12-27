using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Idempotency;
using WorkflowManager.Core.ReferenceNumbers;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Submits the draft of a correspondence (Annex A: <c>Draft → Submit</c>).
/// </summary>
/// <remarks>
/// The reference number is taken here and never before: the sequence of the CMS is
/// burned on submit, not on the creation of the draft. The number never changes
/// afterwards, and a submit that is retried burns no second number — the placeholder of
/// the draft is what makes the allocation idempotent.
/// </remarks>
public sealed record SubmitCorrespondenceRequest
    : IRequest<SubmitCorrespondenceResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the correspondence belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The correspondence being submitted.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>
    /// The level that is asked for on this submit. The effective level is the higher of
    /// the level the item carries and the level that was asked for.
    /// </summary>
    public CorrespondenceClassification? RequestedClassification { get; init; }

    /// <summary>
    /// The key of the write (D11). The contract requires it on every non-GET operation,
    /// and a write without one is refused before it touches anything.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.submitted";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceSubmit.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The number of the item is not carried: the trail of the platform keeps the record
    /// of the request, and the number of the sequence belongs to the item itself.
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

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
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
    /// <summary>
    /// The most characters of the key of a write.
    /// </summary>
    /// <remarks>
    /// The rule lives in the domain (<see cref="IdempotencyKeyLimits"/>), and the name is
    /// kept here for the requests that already read it.
    /// </remarks>
    public const int MaxIdempotencyKeyLength = IdempotencyKeyLimits.MaxLength;
}

/// <summary>The correspondence after the submit.</summary>
public sealed record SubmitCorrespondenceResponse(CorrespondenceView Correspondence);

/// <summary>
/// Submits the draft of a correspondence and takes its reference number.
/// </summary>
public sealed class SubmitCorrespondenceHandler(
    ICorrespondenceRepository repository,
    IReferenceNumberAllocator allocator,
    IUnitOfWork unitOfWork,
    IClock clock)
    : IRequestHandler<SubmitCorrespondenceRequest, SubmitCorrespondenceResponse>
{
    public async Task<SubmitCorrespondenceResponse> HandleAsync(
        SubmitCorrespondenceRequest request,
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

        if (!correspondence.IsDraft)
        {
            // The check is before the number is taken: a submit of an item that is not a
            // draft must not burn a number of the sequence.
            throw new DomainConflictException(
                $"The correspondence is in the state '{correspondence.State.ToWire()}' and cannot be submitted.");
        }

        // The transaction of the request is opened before the number is taken: the claim of
        // the placeholder, the number of the sequence and the item that carries the
        // number are written together, or not at all. A number that was taken and not
        // written would be burned for nothing.
        await unitOfWork.FlushAsync(cancellationToken);

        var allocation = await allocator.AllocateAsync(
            new ReferenceNumberAllocationCommand(
                request.TenantId,
                correspondence.Id,
                correspondence.DraftPlaceholder,
                ReferenceNumberFormat.DefaultSequenceName),
            cancellationToken);

        var now = clock.UtcNow;

        if (request.RequestedClassification is { } requested)
        {
            // A level that is lower than the one the item carries is ignored: the item
            // never becomes less protected than it is.
            correspondence.ApplyRequestedClassification(requested, now);
        }

        correspondence.Submit(allocation.RefNumber, now);

        await repository.SaveAsync(correspondence, cancellationToken);

        return new SubmitCorrespondenceResponse(CorrespondenceView.Of(correspondence));
    }
}
