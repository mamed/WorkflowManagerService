using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Auditing;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.CmsAudit;

/// <summary>
/// Appends an audit record on behalf of the backend-for-frontend (P1-T4 of the CMS).
/// </summary>
/// <remarks>
/// The trail of the platform is appended and never changed, so an append that is retried
/// must not write a second record: the key of the write is what tells the two apart, and
/// the append answers with the record that is there. The record is written once.
/// <para>
/// The caller is the service principal of the backend-for-frontend. When it acts on behalf
/// of a human user it names that user in <c>X-Actor-Id</c>, and the platform validates the
/// actor against the tenant of the token before it records him; a pure system call records
/// <c>system:cms-bff</c>.
/// </para>
/// </remarks>
public sealed record AppendCmsAuditEventRequest
    : IRequest<AppendCmsAuditEventResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the record belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The action the appended record describes.</summary>
    public string EventAction { get; init; } = string.Empty;

    /// <summary>The type of the resource the appended record describes.</summary>
    public string EventResourceType { get; init; } = string.Empty;

    /// <summary>The identifier of the resource the appended record describes.</summary>
    public string EventResourceId { get; init; } = string.Empty;

    /// <summary>The outcome the appended record carries.</summary>
    public AuditOutcome Outcome { get; init; }

    /// <summary>Groups every record produced by one logical business operation.</summary>
    public string CorrelationId { get; init; } = string.Empty;

    /// <summary>
    /// The moment the appended record describes. When the caller names none, the record
    /// carries the moment of the append.
    /// </summary>
    public DateTimeOffset? EventTimestampUtc { get; init; }

    /// <summary>The sanitized payload of the appended record. Never a secret.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// The key of the write. The same key is one append, and a retry answers with the
    /// record that is there.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    /// <summary>
    /// The user the service principal acts for, as the <c>X-Actor-Id</c> header carries
    /// it. When it is absent the append is a pure system call.
    /// </summary>
    public string? ActorUserId { get; init; }

    /// <summary>The action of the request itself, as the trail of the platform carries it.</summary>
    public string Action => "CmsAudit.Append";

    public string ResourceType => "CmsAuditEvent";

    public string ResourceId => IdempotencyKey;

    public string RequiredPermission => PermissionKey.WorkflowCmsAuditAppend.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep: the action and the
    /// resource of the record it appended, and not the payload of the record - the payload
    /// is the data of the caller, and the trail of the platform never carries it.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["event_action"] = EventAction,
            ["event_resource_type"] = EventResourceType,
            ["event_resource_id"] = EventResourceId,
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(EventAction))
        {
            yield return new ValidationFailure(nameof(EventAction), "The action of the record is required.");
        }

        if (string.IsNullOrWhiteSpace(EventResourceType))
        {
            yield return new ValidationFailure(nameof(EventResourceType), "The resource type of the record is required.");
        }

        if (string.IsNullOrWhiteSpace(EventResourceId))
        {
            yield return new ValidationFailure(nameof(EventResourceId), "The resource identifier of the record is required.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            // The key of the write is what makes a retried append safe, so a write
            // without one is refused before it touches anything.
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > MaxIdempotencyKeyLength)
        {
            yield return new ValidationFailure(
                nameof(IdempotencyKey),
                $"A key of idempotency is at most {MaxIdempotencyKeyLength} characters long.");
        }

        if (!string.IsNullOrWhiteSpace(ActorUserId) && ActorUserId.Length > MaxActorIdLength)
        {
            yield return new ValidationFailure(
                nameof(ActorUserId),
                $"An actor identifier is at most {MaxActorIdLength} characters long.");
        }
    }

    /// <summary>The longest key of the write the platform accepts.</summary>
    public const int MaxIdempotencyKeyLength = 128;

    /// <summary>The longest actor identifier the platform accepts.</summary>
    public const int MaxActorIdLength = 128;

    /// <summary>The actor of a pure system call: the backend-for-frontend itself.</summary>
    public const string SystemActor = "system:cms-bff";
}

/// <summary>
/// The record that was appended, and whether the write was a replay of one that already
/// went through.
/// </summary>
public sealed record AppendCmsAuditEventResponse(Guid EventId, bool Replayed);

/// <summary>
/// Appends the audit record of the backend-for-frontend, and validates the actor it acts
/// for.
/// </summary>
public sealed class AppendCmsAuditEventHandler(
    ICmsAuditAppendStore store,
    IDirectoryReader directory,
    IUnitOfWork unitOfWork,
    IClock clock)
    : IRequestHandler<AppendCmsAuditEventRequest, AppendCmsAuditEventResponse>
{
    public async Task<AppendCmsAuditEventResponse> HandleAsync(
        AppendCmsAuditEventRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The actor of the record: the user the service principal acts for, when it names
        // one, and the backend-for-frontend itself when the call is a pure system call.
        var actor = await ResolveActorAsync(request, cancellationToken);

        var auditEvent = AuditEvent.Create(
            request.TenantId,
            request.CorrelationId,
            request.EventAction,
            request.EventResourceType,
            request.EventResourceId,
            request.Outcome,
            request.EventTimestampUtc ?? clock.UtcNow,
            actor,
            request.Metadata);

        // The transaction of the request is opened before the append: the key of the
        // write and the record it wrote are written together, or not at all. A claim
        // without its record would answer a retry with an id that names no record.
        await unitOfWork.FlushAsync(cancellationToken);

        var result = await store.AppendAsync(auditEvent, request.IdempotencyKey, cancellationToken);

        return new AppendCmsAuditEventResponse(result.EventId, result.Replayed);
    }

    /// <summary>
    /// The actor of the record, validated against the tenant of the token.
    /// </summary>
    /// <remarks>
    /// A service principal that acts for a human user names that user, and the platform
    /// checks the user is one of the tenant before it records him - an actor of another
    /// tenant is not an actor of this one. A call that names no user is a pure system
    /// call, and the actor is the backend-for-frontend itself.
    /// </remarks>
    private async Task<string> ResolveActorAsync(
        AppendCmsAuditEventRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ActorUserId))
        {
            return AppendCmsAuditEventRequest.SystemActor;
        }

        var actor = request.ActorUserId.Trim();

        var user = await directory.FindUserAsync(request.TenantId, actor, cancellationToken);

        if (user is null)
        {
            // The actor is not a user of the tenant: the platform does not record an
            // actor it cannot place in the tenant of the token.
            throw new ValidationException(
            [
                new ValidationFailure(
                    nameof(request.ActorUserId),
                    "The actor is not a user of the tenant."),
            ]);
        }

        return actor;
    }
}
