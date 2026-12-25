using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Creates the draft of a correspondence (Annex A: <c>(new) → Draft</c>).
/// </summary>
/// <remarks>
/// The draft carries a placeholder instead of a reference number: the number of the
/// sequence of the CMS is taken on submit and never before, so a draft that is never
/// submitted never burns a number.
/// </remarks>
public sealed record CreateCorrespondenceRequest
    : IRequest<CreateCorrespondenceResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the correspondence belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>
    /// The identity of the item that is created.
    /// </summary>
    /// <remarks>
    /// The request carries the identity and not the handler, because the record of the
    /// creation has to point at the item it created: the trail of an item is read by
    /// the identity of the item, and a record that names no item is in no trail.
    /// </remarks>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The user who holds the draft: the caller who creates it.</summary>
    public string HolderUserId { get; init; } = string.Empty;

    /// <summary>The kind of the item.</summary>
    public CorrespondenceType Type { get; init; }

    /// <summary>The subject of the item.</summary>
    public string Subject { get; init; } = string.Empty;

    /// <summary>The body of the item.</summary>
    public string? Body { get; init; }

    /// <summary>The level that is asked for. The effective level is computed on the server.</summary>
    public CorrespondenceClassification Classification { get; init; }

    /// <summary>The name of the correspondent, as it was given.</summary>
    public string? CorrespondentName { get; init; }

    /// <summary>The identity of the correspondent, when it is known.</summary>
    public Guid? CorrespondentId { get; init; }

    /// <summary>The approved template the draft starts from.</summary>
    public Guid? TemplateId { get; init; }

    /// <summary>The deadline of the item. It is stored, and it is never derived at read time.</summary>
    public DateTimeOffset? DueAtUtc { get; init; }

    /// <summary>
    /// The key of the write (D11). The contract requires it on every non-GET operation,
    /// and a write without one is refused before it touches anything.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.created";

    public string ResourceType => "Correspondence";

    /// <summary>The item the request creates, and the record of the creation points at it.</summary>
    public string ResourceId => Id.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceCreate.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The subject and the body of the item are the data of the caller and they are
    /// forbidden in the trail (Annex E): the record says what kind of item it was and at
    /// what level, and nothing else.
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["correspondence_type"] = Type.ToWire(),
            ["classification"] = Classification.ToWire(),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(HolderUserId))
        {
            yield return new ValidationFailure(nameof(HolderUserId), "A holder is required.");
        }

        if (string.IsNullOrWhiteSpace(Subject))
        {
            yield return new ValidationFailure(nameof(Subject), "A subject is required.");
        }
        else if (Subject.Length > 1000)
        {
            yield return new ValidationFailure(nameof(Subject), "A subject is at most 1000 characters long.");
        }

        if (Body is { Length: > 200000 })
        {
            yield return new ValidationFailure(nameof(Body), "A body is at most 200000 characters long.");
        }

        if (CorrespondentName is { Length: > 500 })
        {
            yield return new ValidationFailure(
                nameof(CorrespondentName),
                "The name of a correspondent is at most 500 characters long.");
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
    public const int MaxIdempotencyKeyLength = 128;
}

/// <summary>The draft that was created.</summary>
public sealed record CreateCorrespondenceResponse(CorrespondenceView Correspondence);

/// <summary>
/// Creates the draft of a correspondence.
/// </summary>
public sealed class CreateCorrespondenceHandler(
    ICorrespondenceRepository repository,
    IClock clock)
    : IRequestHandler<CreateCorrespondenceRequest, CreateCorrespondenceResponse>
{
    public async Task<CreateCorrespondenceResponse> HandleAsync(
        CreateCorrespondenceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var correspondence = Correspondence.Create(
            request.Id,
            request.TenantId,
            request.HolderUserId,
            request.HolderUserId,
            request.Type,
            request.Subject,
            request.Body,
            request.Classification,
            request.CorrespondentName,
            request.CorrespondentId,
            request.TemplateId,
            request.DueAtUtc,
            clock.UtcNow);

        await repository.AddAsync(correspondence, cancellationToken);

        return new CreateCorrespondenceResponse(CorrespondenceView.Of(correspondence));
    }
}
