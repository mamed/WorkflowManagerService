using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Notes;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Notes;

/// <summary>
/// Writes a note about a correspondence.
/// </summary>
/// <remarks>
/// The note belongs to the item and carries its level: the effective level is the higher
/// of the level of the item and the level that was asked for (§4.5), so a note is never
/// less protected than the item it is about.
/// <para>
/// The body of the note is the data of the caller, and Annex E forbids it in the trail:
/// the record of the request carries the level of the note and nothing else.
/// </para>
/// </remarks>
public sealed record AddNoteRequest
    : IRequest<AddNoteResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The item the note is about.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The officer who writes the note.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The text of the note.</summary>
    public string Body { get; init; } = string.Empty;

    /// <summary>The level that is asked for. The effective level is computed on the server.</summary>
    public CorrespondenceClassification RequestedClassification { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.note_added";

    public string ResourceType => "Note";

    /// <summary>The identity of the note is not known before the request ran.</summary>
    public string ResourceId => "note";

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceNote.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The body of the note is forbidden in the trail (Annex E): the record says the level
    /// of the note and nothing else.
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["classification"] = RequestedClassification.ToWire(),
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

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        if (string.IsNullOrWhiteSpace(Body))
        {
            yield return new ValidationFailure(nameof(Body), "The text of the note is required.");
        }
        else if (Body.Length > 10000)
        {
            yield return new ValidationFailure(nameof(Body), "The text of the note is at most 10000 characters long.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > 128)
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is at most 128 characters long.");
        }
    }
}

/// <summary>The note that was written.</summary>
public sealed record AddNoteResponse(NoteView Note);

/// <summary>
/// Writes a note about a correspondence.
/// </summary>
public sealed class AddNoteHandler(
    INoteRepository repository,
    ICorrespondenceRepository correspondences,
    IClock clock)
    : IRequestHandler<AddNoteRequest, AddNoteResponse>
{
    public async Task<AddNoteResponse> HandleAsync(
        AddNoteRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var correspondence = await correspondences.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (correspondence is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        var note = Note.Create(
            Guid.NewGuid(),
            request.TenantId,
            request.CorrespondenceId,
            request.UserId,
            request.Body,
            correspondence.Classification,
            request.RequestedClassification,
            clock.UtcNow);

        await repository.AddAsync(note, cancellationToken);

        return new AddNoteResponse(NoteView.Of(note));
    }
}
