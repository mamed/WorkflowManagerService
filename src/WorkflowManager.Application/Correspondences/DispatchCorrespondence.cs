using WorkflowManager.Application.Email;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Dispatches a correspondence (Annex A: <c>Sent | Signed → Dispatch</c>).
/// </summary>
/// <remarks>
/// The dispatch is the work of the platform (D-8): the state machine of Annex A belongs
/// to the platform, and the backend-for-frontend relays.
/// <para>
/// The **message** of the dispatch is the work of the platform too: the outbox of the
/// mail of the CMS (<c>email_outbox</c>) is a table of the CMS that the platform stores
/// and serves, and the round that carries the messages out (<c>email-outbox.dispatch</c>)
/// hands them to the relay of the deployment. The message is written in the transaction
/// of the request that asks for the dispatch, so an item that was dispatched is an item
/// whose message waits for the relay.
/// </para>
/// <para>
/// The **note** of the caller travels with the message and not with the state of the
/// item: it is the text of the caller, and Annex E forbids it in the trail.
/// </para>
/// </remarks>
public sealed record DispatchCorrespondenceRequest
    : IRequest<DispatchCorrespondenceResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the correspondence belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The correspondence being dispatched.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who dispatches the item.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>
    /// Where the item goes: the relay of the mail or another installation of the CMS.
    /// </summary>
    public string Destination { get; init; } = string.Empty;

    /// <summary>
    /// The address the item goes to: the address of the relay or of the other
    /// installation.
    /// </summary>
    public string Recipient { get; init; } = string.Empty;

    /// <summary>
    /// The note of the caller, which travels with the message.
    /// </summary>
    public string? Note { get; init; }

    /// <summary>
    /// The key of the write (D11). The contract requires it on every non-GET operation,
    /// and a write without one is refused before it touches anything.
    /// </summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.dispatched";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceDispatch.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record of the request carries the **destination** and nothing else: the
    /// address, the note, the subject and the body are the data of the caller, and
    /// Annex E forbids them in the trail.
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["correspondence_id"] = CorrespondenceId.ToString(),
            ["destination"] = Destination,
        };

    /// <summary>The longest address a dispatch may name.</summary>
    public const int MaxRecipientLength = 500;

    /// <summary>The longest note a dispatch may carry.</summary>
    public const int MaxNoteLength = 2000;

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

        if (!CorrespondenceDestinations.TryParse(Destination, out _))
        {
            yield return new ValidationFailure(
                nameof(Destination),
                "The destination is one of mail_relay and other_cms.");
        }

        if (string.IsNullOrWhiteSpace(Recipient))
        {
            yield return new ValidationFailure(
                nameof(Recipient),
                "The address of the relay or of the other installation is required.");
        }
        else if (Recipient.Length > MaxRecipientLength)
        {
            yield return new ValidationFailure(
                nameof(Recipient),
                $"The address is at most {MaxRecipientLength} characters long.");
        }

        if (Note is { Length: > MaxNoteLength })
        {
            yield return new ValidationFailure(
                nameof(Note),
                $"The note is at most {MaxNoteLength} characters long.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > SubmitCorrespondenceRequest.MaxIdempotencyKeyLength)
        {
            yield return new ValidationFailure(
                nameof(IdempotencyKey),
                $"A key of idempotency is at most {SubmitCorrespondenceRequest.MaxIdempotencyKeyLength} characters long.");
        }
    }
}

/// <summary>The correspondence after the dispatch.</summary>
public sealed record DispatchCorrespondenceResponse(CorrespondenceView Correspondence);

/// <summary>
/// Dispatches a correspondence.
/// </summary>
public sealed class DispatchCorrespondenceHandler(
    ICorrespondenceRepository repository,
    EnqueueEmailService enqueue,
    IClock clock)
    : IRequestHandler<DispatchCorrespondenceRequest, DispatchCorrespondenceResponse>
{
    public async Task<DispatchCorrespondenceResponse> HandleAsync(
        DispatchCorrespondenceRequest request,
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

        CorrespondenceDestinations.TryParse(request.Destination, out var destination);

        correspondence.Dispatch(request.UserId, clock.UtcNow);

        // The message of the dispatch waits for the relay of the deployment, and it is
        // written in the transaction of this request: an item that was dispatched is an
        // item whose message is on its way out.
        await enqueue.EnqueueAsync(
            request.TenantId,
            correspondence.Id,
            request.Recipient,
            TheSubjectOf(correspondence),
            TheBodyOf(correspondence, request.Note),
            request.IdempotencyKey,
            cancellationToken);

        await repository.SaveAsync(correspondence, cancellationToken);

        return new DispatchCorrespondenceResponse(CorrespondenceView.Of(correspondence));
    }

    /// <summary>
    /// The subject of the message: the subject of the item.
    /// </summary>
    private static string TheSubjectOf(Correspondence correspondence) =>
        correspondence.Subject ?? string.Empty;

    /// <summary>
    /// The body of the message: the body of the item and the note of the caller.
    /// </summary>
    /// <remarks>
    /// The note travels with the message and not with the state of the item: it is the
    /// text of the caller, and it is meant for the receiver.
    /// </remarks>
    private static string TheBodyOf(Correspondence correspondence, string? note)
    {
        var body = correspondence.Body ?? string.Empty;

        if (string.IsNullOrWhiteSpace(note))
        {
            return body;
        }

        return body.Length == 0 ? note : $"{body}\n\n{note}";
    }
}
