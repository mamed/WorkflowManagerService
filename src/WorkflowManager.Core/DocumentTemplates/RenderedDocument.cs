using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.DocumentTemplates;

/// <summary>
/// The record of a document that was rendered (D36, A-18).
/// </summary>
/// <remarks>
/// The rendering happens on the server of the backend-for-frontend (D17): the platform
/// writes no byte of the document and holds no state of the rendering of its own. The
/// **record** of the rendering is the platform's, and it says what was rendered, from
/// which version of which template, and where the bytes of it lie.
/// <para>
/// The record carries the **lock of the document** (A-18): the platform holds it, so
/// that two officers do not render the same document at the same moment. The lock is
/// short, and an officer who holds it may render the document again.
/// </para>
/// <para>
/// The record **inherits the level of its template** (§4.5): the clean object of a
/// rendered document lies under the prefix of the level of the template it was rendered
/// from, and a record of a level the caller may not see is not in the trail of the
/// tenant.
/// </para>
/// </remarks>
public sealed class RenderedDocument
{
    private RenderedDocument(
        Guid id,
        string tenantId,
        string documentId,
        Guid templateId,
        int version,
        string sha256,
        string storageKey,
        CorrespondenceClassification classification,
        string renderedBy,
        DateTimeOffset renderedAtUtc,
        DateTimeOffset lockExpiresAtUtc,
        int rowVersion)
    {
        Id = id;
        TenantId = tenantId;
        DocumentId = documentId;
        TemplateId = templateId;
        Version = version;
        Sha256 = sha256;
        StorageKey = storageKey;
        Classification = classification;
        RenderedBy = renderedBy;
        RenderedAtUtc = renderedAtUtc;
        LockExpiresAtUtc = lockExpiresAtUtc;
        RowVersion = rowVersion;
    }

    /// <summary>The identity of the record.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the record belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The id of the document that was rendered.</summary>
    public string DocumentId { get; }

    /// <summary>The template the document was rendered from.</summary>
    public Guid TemplateId { get; }

    /// <summary>The number of the version of the template the document was rendered from.</summary>
    public int Version { get; }

    /// <summary>The hash of the bytes of the rendered document.</summary>
    public string Sha256 { get; }

    /// <summary>The key of the clean object that carries the bytes of the document.</summary>
    public string StorageKey { get; }

    /// <summary>The level of the record: the level of the template it was rendered from.</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>The officer who rendered the document.</summary>
    public string RenderedBy { get; }

    /// <summary>The moment the document was rendered.</summary>
    public DateTimeOffset RenderedAtUtc { get; }

    /// <summary>The moment the lock of the document is over.</summary>
    public DateTimeOffset LockExpiresAtUtc { get; }

    /// <summary>
    /// The token of the row: a write that lost the race against another request is
    /// refused instead of overwriting the change of the other one.
    /// </summary>
    public int RowVersion { get; private set; }

    /// <summary>
    /// Writes the record of a rendered document.
    /// </summary>
    /// <remarks>
    /// The identity of the record is minted here and not by the caller: the domain
    /// mints the identity of everything it owns.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The id of the document, the hash of the bytes or the key of the object is empty,
    /// or one of them is too long.
    /// </exception>
    public static RenderedDocument Create(
        string tenantId,
        string documentId,
        Guid templateId,
        int version,
        string sha256,
        string storageKey,
        CorrespondenceClassification classification,
        string renderedBy,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(renderedBy);

        if (string.IsNullOrWhiteSpace(documentId))
        {
            throw new ArgumentException("A rendered document needs the id of the document.", nameof(documentId));
        }

        if (documentId.Trim().Length > DocumentTemplatePolicy.DocumentIdMaxLength)
        {
            throw new ArgumentException(
                $"The id of a document is at most {DocumentTemplatePolicy.DocumentIdMaxLength} characters long.",
                nameof(documentId));
        }

        if (version < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(version), version, "A version is numbered from one.");
        }

        if (string.IsNullOrWhiteSpace(sha256))
        {
            throw new ArgumentException("A rendered document needs the hash of its bytes.", nameof(sha256));
        }

        if (sha256.Trim().Length > DocumentTemplatePolicy.RenderedSha256MaxLength)
        {
            throw new ArgumentException(
                $"The hash of the bytes of a rendered document is at most {DocumentTemplatePolicy.RenderedSha256MaxLength} characters long.",
                nameof(sha256));
        }

        if (string.IsNullOrWhiteSpace(storageKey))
        {
            throw new ArgumentException(
                "A rendered document needs the key of the object that carries its bytes.",
                nameof(storageKey));
        }

        if (storageKey.Trim().Length > DocumentTemplatePolicy.RenderedStorageKeyMaxLength)
        {
            throw new ArgumentException(
                $"The key of the object of a rendered document is at most {DocumentTemplatePolicy.RenderedStorageKeyMaxLength} characters long.",
                nameof(storageKey));
        }

        return new RenderedDocument(
            Guid.NewGuid(),
            tenantId.Trim(),
            documentId.Trim(),
            templateId,
            version,
            sha256.Trim().ToLowerInvariant(),
            storageKey.Trim(),
            classification,
            renderedBy.Trim(),
            now,
            now.AddMinutes(DocumentTemplatePolicy.DocumentLockMinutes),
            0);
    }

    /// <summary>
    /// The row of the record, as it comes back from the store.
    /// </summary>
    public static RenderedDocument Restore(
        Guid id,
        string tenantId,
        string documentId,
        Guid templateId,
        int version,
        string sha256,
        string storageKey,
        CorrespondenceClassification classification,
        string renderedBy,
        DateTimeOffset renderedAtUtc,
        DateTimeOffset lockExpiresAtUtc,
        int rowVersion) =>
        new(
            id,
            tenantId,
            documentId,
            templateId,
            version,
            sha256,
            storageKey,
            classification,
            renderedBy,
            renderedAtUtc,
            lockExpiresAtUtc,
            rowVersion);

    /// <summary>
    /// The document is free to be rendered by the caller: nobody else holds the lock of
    /// it.
    /// </summary>
    /// <remarks>
    /// An expired lock is no lock: a pod that is gone does not lock a document for ever,
    /// and the officer that holds the lock may render the document again.
    /// </remarks>
    /// <exception cref="TemplateLockConflictException">
    /// Another officer holds the lock of the document.
    /// </exception>
    public void EnsureTheDocumentIsFree(string userId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        if (!string.Equals(RenderedBy, userId, StringComparison.Ordinal) &&
            LockExpiresAtUtc > now)
        {
            throw new TemplateLockConflictException(
                "The document is held by another officer, and it may not be rendered at the same moment.",
                RenderedBy,
                LockExpiresAtUtc);
        }
    }

    /// <summary>The aggregate learns the token of the row it was written with.</summary>
    public void AcceptRowVersion(int rowVersion) => RowVersion = rowVersion;
}
