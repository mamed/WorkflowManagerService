using WorkflowManager.Core.Attachments;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.DocumentTemplates;

/// <summary>
/// A version of a template of a document (D17).
/// </summary>
/// <remarks>
/// The versions are **append-only**: a version that is approved is immutable, and a
/// change creates the next version. A version therefore carries the bytes of the file
/// it names — the key of the object and the hash of its content — and never the bytes
/// themselves.
/// <para>
/// The version is born waiting for the approval of somebody else, and the four eyes of
/// the approval are unconditional: the author of a version may not approve it.
/// </para>
/// <para>
/// The version **inherits the level of its template** (D17): a version of a template
/// that is <c>Secret</c> is <c>Secret</c>, and a version never lowers the level of the
/// template it belongs to.
/// </para>
/// </remarks>
public sealed class DocumentTemplateVersion
{
    private DocumentTemplateVersion(
        Guid id,
        string tenantId,
        Guid templateId,
        int version,
        string storageKey,
        string contentSha256,
        IReadOnlyList<string> placeholders,
        CorrespondenceClassification classification,
        DocumentTemplateVersionStatus status,
        string author,
        string? approvedBy,
        DateTimeOffset? approvedAtUtc,
        string? refusalReason,
        DateTimeOffset createdAtUtc,
        int rowVersion)
    {
        Id = id;
        TenantId = tenantId;
        TemplateId = templateId;
        Version = version;
        StorageKey = storageKey;
        ContentSha256 = contentSha256;
        Placeholders = placeholders;
        Classification = classification;
        Status = status;
        Author = author;
        ApprovedBy = approvedBy;
        ApprovedAtUtc = approvedAtUtc;
        RefusalReason = refusalReason;
        CreatedAtUtc = createdAtUtc;
        RowVersion = rowVersion;
    }

    /// <summary>The identity of the version.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the version belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The template the version belongs to.</summary>
    public Guid TemplateId { get; }

    /// <summary>
    /// The number of the version: the versions of a template are numbered, and the
    /// number is unique for a template.
    /// </summary>
    public int Version { get; }

    /// <summary>
    /// The key of the object that carries the bytes of the file of the version.
    /// </summary>
    /// <remarks>
    /// The bytes live in the store of the objects and not in the row: a row of the
    /// database carries a key and a hash, and not a document.
    /// </remarks>
    public string StorageKey { get; }

    /// <summary>The hash of the bytes of the file of the version.</summary>
    public string ContentSha256 { get; }

    /// <summary>
    /// The names of the placeholders the file of the version carries.
    /// </summary>
    /// <remarks>
    /// The names are the names of the merge: the render fills every placeholder of the
    /// version with a value, and a value that names a placeholder the version does not
    /// carry is refused (D17).
    /// </remarks>
    public IReadOnlyList<string> Placeholders { get; }

    /// <summary>The level of sensitivity of the version: the level of its template.</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>The state of the version.</summary>
    public DocumentTemplateVersionStatus Status { get; private set; }

    /// <summary>The officer who wrote the version: the one who may not approve it.</summary>
    public string Author { get; }

    /// <summary>
    /// The officer who decided about the version, when one did: the approver or the
    /// refuser.
    /// </summary>
    /// <remarks>
    /// The wire carries the name under <c>approved_by</c> (the contract of the CMS names
    /// the two moments of the decision), and a decision that names nobody is a decision
    /// that was never taken.
    /// </remarks>
    public string? ApprovedBy { get; private set; }

    /// <summary>The moment the version was decided about, when it was.</summary>
    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    /// <summary>The reason of the refusal, when the version was refused.</summary>
    public string? RefusalReason { get; private set; }

    /// <summary>The moment the version was created.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// The token of the row: a write that lost the race against another request is
    /// refused instead of overwriting the change of the other one.
    /// </summary>
    public int RowVersion { get; private set; }

    /// <summary>
    /// Creates a version of a template.
    /// </summary>
    /// <remarks>
    /// The version is born waiting for the approval of somebody else: the approval is
    /// the next step of the life of the version, and it is not the author who makes it.
    /// <para>
    /// The identity of the version is minted here and not by the caller: the domain mints
    /// the identity of everything it owns.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The key of the object or the hash of the content is empty, the key of the object
    /// lies under another prefix, or the placeholders are too many or one of them has no
    /// name.
    /// </exception>
    public static DocumentTemplateVersion Create(
        string tenantId,
        Guid templateId,
        int version,
        string storageKey,
        string contentSha256,
        IReadOnlyList<string>? placeholders,
        CorrespondenceClassification classification,
        string author,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(author);

        if (version < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(version), version, "A version is numbered from one.");
        }

        if (string.IsNullOrWhiteSpace(storageKey))
        {
            throw new ArgumentException("A version needs the key of the object of its file.", nameof(storageKey));
        }

        if (storageKey.Trim().Length > DocumentTemplatePolicy.StorageKeyMaxLength)
        {
            throw new ArgumentException(
                $"The key of the object of a version is at most {DocumentTemplatePolicy.StorageKeyMaxLength} characters long.",
                nameof(storageKey));
        }

        if (string.IsNullOrWhiteSpace(contentSha256))
        {
            throw new ArgumentException("A version needs the hash of the content of its file.", nameof(contentSha256));
        }

        if (contentSha256.Trim().Length > DocumentTemplatePolicy.Sha256MaxLength)
        {
            throw new ArgumentException(
                $"The hash of the content of a version is at most {DocumentTemplatePolicy.Sha256MaxLength} characters long.",
                nameof(contentSha256));
        }

        // The clean object of a version lies under the prefix of the level of the
        // template the version belongs to: an object that lies under the prefix of
        // another level would be found by a caller who may not see the template it
        // belongs to (§4.5).
        if (!AttachmentStoragePrefixes.Holds(storageKey, classification))
        {
            throw new ArgumentException(
                $"The key of the clean object must lie under '{AttachmentStoragePrefixes.For(classification)}'.",
                nameof(storageKey));
        }

        var names = TheNamesOf(placeholders);

        return new DocumentTemplateVersion(
            Guid.NewGuid(),
            tenantId.Trim(),
            templateId,
            version,
            storageKey.Trim(),
            contentSha256.Trim().ToLowerInvariant(),
            names,
            classification,
            DocumentTemplateVersionStatus.PendingApproval,
            author.Trim(),
            null,
            null,
            null,
            now,
            0);
    }

    /// <summary>
    /// The names of the placeholders, without a name twice and without a name that is
    /// not a name.
    /// </summary>
    /// <remarks>
    /// A placeholder that is named twice is **refused** and not counted once: a version
    /// that names the same placeholder twice is a version that says something the caller
    /// did not ask for, and the caller is told instead of being left to believe that the
    /// version carries two placeholders where it carries one.
    /// </remarks>
    /// <exception cref="TemplatePlaceholderRefusedException">
    /// A name of a placeholder is empty, too long, or named twice.
    /// </exception>
    private static IReadOnlyList<string> TheNamesOf(IReadOnlyList<string>? placeholders)
    {
        if (placeholders is null || placeholders.Count == 0)
        {
            return [];
        }

        if (placeholders.Count > DocumentTemplatePolicy.MaxPlaceholders)
        {
            throw new TemplatePlaceholderRefusedException(
                $"A version carries at most {DocumentTemplatePolicy.MaxPlaceholders} placeholders.",
                string.Empty);
        }

        var names = new List<string>(placeholders.Count);

        foreach (var placeholder in placeholders)
        {
            var name = placeholder?.Trim() ?? string.Empty;

            if (name.Length == 0)
            {
                throw new TemplatePlaceholderRefusedException("A placeholder needs a name.", name);
            }

            if (name.Length > DocumentTemplatePolicy.PlaceholderNameMaxLength)
            {
                throw new TemplatePlaceholderRefusedException(
                    $"The name of a placeholder is at most {DocumentTemplatePolicy.PlaceholderNameMaxLength} characters long.",
                    name);
            }

            if (names.Contains(name, StringComparer.Ordinal))
            {
                throw new TemplatePlaceholderRefusedException(
                    $"The placeholder '{name}' is named twice.",
                    name);
            }

            names.Add(name);
        }

        return names;
    }

    /// <summary>
    /// The row of the version, as it comes back from the store.
    /// </summary>
    public static DocumentTemplateVersion Restore(
        Guid id,
        string tenantId,
        Guid templateId,
        int version,
        string storageKey,
        string contentSha256,
        IReadOnlyList<string>? placeholders,
        CorrespondenceClassification classification,
        DocumentTemplateVersionStatus status,
        string author,
        string? approvedBy,
        DateTimeOffset? approvedAtUtc,
        string? refusalReason,
        DateTimeOffset createdAtUtc,
        int rowVersion) =>
        new(
            id,
            tenantId,
            templateId,
            version,
            storageKey,
            contentSha256,
            placeholders ?? [],
            classification,
            status,
            author,
            approvedBy,
            approvedAtUtc,
            refusalReason,
            createdAtUtc,
            rowVersion);

    /// <summary>
    /// The version is approved: it is immutable, and it may be rendered.
    /// </summary>
    /// <remarks>
    /// The four eyes of the approval are unconditional: the author of a version may not
    /// approve it, and a version that is approved is never written again.
    /// </remarks>
    /// <exception cref="DomainConflictException">
    /// The version does not wait for the approval, or the approver is the author.
    /// </exception>
    public void Approve(string approver, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(approver);

        if (Status != DocumentTemplateVersionStatus.PendingApproval)
        {
            throw new DomainConflictException(
                "The version does not wait for the approval, and it cannot be approved.");
        }

        if (string.Equals(approver.Trim(), Author, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainConflictException(
                "The author of a version may not approve it: the approval has two eyes.");
        }

        Status = DocumentTemplateVersionStatus.Active;
        ApprovedBy = approver.Trim();
        ApprovedAtUtc = now;
    }

    /// <summary>
    /// The approval is refused: the version stays with the reason of the refusal, and it
    /// may not be rendered.
    /// </summary>
    /// <exception cref="DomainConflictException">
    /// The version does not wait for the approval.
    /// </exception>
    /// <exception cref="TemplateRefusalReasonRefusedException">
    /// The reason is longer than the row that carries it.
    /// </exception>
    public void Refuse(string approver, string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(approver);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status != DocumentTemplateVersionStatus.PendingApproval)
        {
            throw new DomainConflictException(
                "The version does not wait for the approval, and it cannot be refused.");
        }

        if (string.Equals(approver.Trim(), Author, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainConflictException(
                "The author of a version may not refuse it: the approval has two eyes.");
        }

        // The reason is the text of the officer and it stays with the version: it is
        // bounded by the length of the column that carries it, so a reason that does not
        // fit is refused instead of being lost by the database.
        var trimmedReason = reason.Trim();

        if (trimmedReason.Length > DocumentTemplatePolicy.RefusalReasonMaxLength)
        {
            throw new TemplateRefusalReasonRefusedException(
                trimmedReason.Length,
                DocumentTemplatePolicy.RefusalReasonMaxLength);
        }

        Status = DocumentTemplateVersionStatus.Refused;
        ApprovedBy = approver.Trim();
        ApprovedAtUtc = now;
        RefusalReason = trimmedReason;
    }

    /// <summary>Whether the version may be rendered.</summary>
    public bool IsActive => Status == DocumentTemplateVersionStatus.Active;

    /// <summary>The aggregate learns the token of the row it was written with.</summary>
    public void AcceptRowVersion(int rowVersion) => RowVersion = rowVersion;
}
