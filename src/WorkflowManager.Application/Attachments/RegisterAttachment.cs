using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Attachments;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Attachments;

/// <summary>
/// Registers an attachment of a correspondence.
/// </summary>
/// <remarks>
/// The clean object has already been written by the backend-for-frontend: the size and
/// the magic bytes were checked, the object was in the quarantine of the antivirus and
/// the antivirus answered that it is clean. The platform records the metadata of it and
/// the key under which the object lies.
/// <para>
/// The level of the attachment never goes down (§4.5): the effective level is the higher
/// of the level of the item and the level that was asked for, and the key of the object
/// has to lie under the prefix of that level.
/// </para>
/// </remarks>
public sealed record RegisterAttachmentRequest
    : IRequest<RegisterAttachmentResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The item the attachment belongs to.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who registers the attachment.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The kind of the attachment.</summary>
    public AttachmentKind Kind { get; init; }

    /// <summary>The name of the file, as it was given.</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>The type of the content of the file.</summary>
    public string ContentType { get; init; } = string.Empty;

    /// <summary>The size of the content of the file, in bytes.</summary>
    public long SizeBytes { get; init; }

    /// <summary>The hash of the content of the clean object.</summary>
    public string Sha256 { get; init; } = string.Empty;

    /// <summary>The level that is asked for. The effective level is computed on the server.</summary>
    public CorrespondenceClassification RequestedClassification { get; init; }

    /// <summary>The key of the clean object, in the store of the objects.</summary>
    public string StorageKey { get; init; } = string.Empty;

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.attachment_registered";

    public string ResourceType => "Attachment";

    /// <summary>The identity of the attachment is not known before the request ran.</summary>
    public string ResourceId => "attachment";

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceAttach.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The name of the file is forbidden in the trail (Annex E), and so is the content of
    /// the object: the record says the kind of the attachment, its level and its size,
    /// and nothing else.
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["attachment_kind"] = Kind.ToWire(),
            ["classification"] = RequestedClassification.ToWire(),
            ["size_bytes"] = SizeBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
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

        if (string.IsNullOrWhiteSpace(FileName))
        {
            yield return new ValidationFailure(nameof(FileName), "The name of the file is required.");
        }
        else if (FileName.Length > 500)
        {
            yield return new ValidationFailure(nameof(FileName), "The name of the file is at most 500 characters long.");
        }

        if (string.IsNullOrWhiteSpace(ContentType))
        {
            yield return new ValidationFailure(nameof(ContentType), "The type of the content is required.");
        }
        else if (ContentType.Length > 200)
        {
            yield return new ValidationFailure(nameof(ContentType), "The type of the content is at most 200 characters long.");
        }

        if (SizeBytes < 0)
        {
            yield return new ValidationFailure(nameof(SizeBytes), "The size of the content cannot be negative.");
        }

        if (string.IsNullOrWhiteSpace(Sha256))
        {
            yield return new ValidationFailure(nameof(Sha256), "The hash of the content is required.");
        }
        else if (Sha256.Length != 64 || !Sha256.All(character => char.IsAsciiDigit(character) || (char.IsAsciiLetter(character) && char.ToLowerInvariant(character) is >= 'a' and <= 'f')))
        {
            yield return new ValidationFailure(nameof(Sha256), "The hash of the content is 64 hexadecimal characters.");
        }

        if (string.IsNullOrWhiteSpace(StorageKey))
        {
            yield return new ValidationFailure(nameof(StorageKey), "The key of the clean object is required.");
        }
        else if (StorageKey.Length > 500)
        {
            yield return new ValidationFailure(nameof(StorageKey), "The key of the clean object is at most 500 characters long.");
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

/// <summary>The attachment that was registered.</summary>
public sealed record RegisterAttachmentResponse(AttachmentView Attachment);

/// <summary>
/// Registers an attachment of a correspondence.
/// </summary>
public sealed class RegisterAttachmentHandler(
    IAttachmentRepository repository,
    ICorrespondenceRepository correspondences,
    IClock clock)
    : IRequestHandler<RegisterAttachmentRequest, RegisterAttachmentResponse>
{
    public async Task<RegisterAttachmentResponse> HandleAsync(
        RegisterAttachmentRequest request,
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

        Attachment attachment;

        try
        {
            attachment = Attachment.Create(
                Guid.NewGuid(),
                request.TenantId,
                request.CorrespondenceId,
                request.Kind,
                request.FileName,
                request.ContentType,
                request.SizeBytes,
                request.Sha256,
                request.StorageKey,
                request.UserId,
                correspondence.Classification,
                request.RequestedClassification,
                clock.UtcNow);
        }
        catch (ArgumentException mismatch)
        {
            // The key of the clean object lies under the wrong prefix: the object was
            // written where a caller who may not see the item would find it.
            throw new ValidationException(
            [
                new ValidationFailure(nameof(request.StorageKey), mismatch.Message),
            ]);
        }

        await repository.AddAsync(attachment, cancellationToken);

        return new RegisterAttachmentResponse(AttachmentView.Of(attachment));
    }
}
