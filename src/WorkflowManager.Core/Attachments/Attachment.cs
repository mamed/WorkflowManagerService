using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Attachments;

/// <summary>
/// An attachment of a correspondence: the scan, an enclosure or the letter that leaves
/// the organisation.
/// </summary>
/// <remarks>
/// The row carries the metadata and never the bytes: the clean object lives in the store
/// of the objects, under the prefix of the level of the attachment, and the row carries
/// the key of it and the hash of its content.
/// <para>
/// The level of the attachment never goes down: the effective level is the higher of the
/// level of the item it belongs to and the level that was asked for (§4.5).
/// </para>
/// </remarks>
public sealed class Attachment
{
    private Attachment(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        AttachmentKind kind,
        string fileName,
        string contentType,
        long sizeBytes,
        string sha256,
        CorrespondenceClassification classification,
        string storageKey,
        string uploadedByUserId,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        CorrespondenceId = correspondenceId;
        Kind = kind;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        Classification = classification;
        StorageKey = storageKey;
        UploadedByUserId = uploadedByUserId;
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>The identity of the attachment.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the attachment belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The item the attachment belongs to.</summary>
    public Guid CorrespondenceId { get; }

    /// <summary>The kind of the attachment.</summary>
    public AttachmentKind Kind { get; }

    /// <summary>The name of the file, as it was given.</summary>
    public string FileName { get; }

    /// <summary>The type of the content of the file.</summary>
    public string ContentType { get; }

    /// <summary>The size of the content of the file, in bytes.</summary>
    public long SizeBytes { get; }

    /// <summary>The hash of the content of the clean object.</summary>
    public string Sha256 { get; }

    /// <summary>The effective level of the attachment.</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>The key of the clean object, in the store of the objects.</summary>
    public string StorageKey { get; }

    /// <summary>The user who registered the attachment.</summary>
    public string UploadedByUserId { get; }

    /// <summary>When the attachment was registered.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Registers an attachment of an item.
    /// </summary>
    /// <param name="parentClassification">
    /// The level of the item the attachment belongs to. The attachment is never less
    /// protected than the item it belongs to.
    /// </param>
    /// <param name="requestedClassification">
    /// The level that was asked for. A level that is lower than the one of the item is
    /// ignored.
    /// </param>
    /// <exception cref="ArgumentException">
    /// The key of the clean object does not lie under the prefix of the effective level.
    /// </exception>
    public static Attachment Create(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        AttachmentKind kind,
        string fileName,
        string contentType,
        long sizeBytes,
        string sha256,
        string storageKey,
        string uploadedByUserId,
        CorrespondenceClassification parentClassification,
        CorrespondenceClassification requestedClassification,
        DateTimeOffset createdAtUtc)
    {
        var effective = parentClassification.Effective(requestedClassification);

        if (!AttachmentStoragePrefixes.Holds(storageKey, effective))
        {
            throw new ArgumentException(
                $"The key of the clean object must lie under '{AttachmentStoragePrefixes.For(effective)}'.",
                nameof(storageKey));
        }

        return new Attachment(
            id,
            tenantId,
            correspondenceId,
            kind,
            fileName,
            contentType,
            sizeBytes,
            sha256,
            effective,
            storageKey,
            uploadedByUserId,
            createdAtUtc);
    }

    /// <summary>
    /// Reads an attachment back out of the row it was written on.
    /// </summary>
    /// <remarks>
    /// The factory is not a way to register an attachment: it is the way to read one, and
    /// it keeps the state of the row, so a read attachment carries the level it was
    /// written with.
    /// </remarks>
    public static Attachment Restore(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        AttachmentKind kind,
        string fileName,
        string contentType,
        long sizeBytes,
        string sha256,
        CorrespondenceClassification classification,
        string storageKey,
        string uploadedByUserId,
        DateTimeOffset createdAtUtc) =>
        new(
            id,
            tenantId,
            correspondenceId,
            kind,
            fileName,
            contentType,
            sizeBytes,
            sha256,
            classification,
            storageKey,
            uploadedByUserId,
            createdAtUtc);
}
