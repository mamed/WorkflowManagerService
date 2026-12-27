using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.DocumentTemplates;

/// <summary>
/// A template of a document (D17): the letter that the house writes over and over
/// again, with its versions.
/// </summary>
/// <remarks>
/// The row is the one of Annex B of the frozen baseline (D17): <c>document_templates</c>.
/// The platform stores it and serves it, and the names of the tables of the CMS are
/// written down in the CMS itself.
/// <para>
/// The **versions are append-only**: a version that is approved is immutable, and a
/// change creates the next version. The template carries the id of the version that may
/// be rendered, and the version that is rendered is the one the caller names — the
/// template names the version that is current, and the render names the version it
/// renders.
/// </para>
/// <para>
/// The **level of the template never goes down** (§4.5): the level is fixed when the
/// template is created, and no change of the template lowers it. A version **inherits**
/// the level of its template (D17).
/// </para>
/// <para>
/// The **state of the template follows its versions**: a version that waits for the
/// approval makes the template <c>pending_approval</c>, an approved version makes the
/// template <c>active</c> and names itself, and a refused version leaves the template
/// <c>draft</c> again. The state is a label the caller may set as well — a template
/// that is retired is <c>deprecated</c> — but the state that guards the rendering is
/// the state of the **version**: only a version that is <c>active</c> may be rendered.
/// </para>
/// </remarks>
public sealed class DocumentTemplate
{
    private DocumentTemplate(
        Guid id,
        string tenantId,
        string code,
        string nameAr,
        string nameEn,
        DocumentTemplateKind kind,
        CorrespondenceClassification classification,
        DocumentTemplateStatus status,
        Guid? activeVersionId,
        string createdBy,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        int rowVersion)
    {
        Id = id;
        TenantId = tenantId;
        Code = code;
        NameAr = nameAr;
        NameEn = nameEn;
        Kind = kind;
        Classification = classification;
        Status = status;
        ActiveVersionId = activeVersionId;
        CreatedBy = createdBy;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
        RowVersion = rowVersion;
        ContentSha256 = DocumentTemplateContentHash.Of(code, nameAr, nameEn, kind, status, activeVersionId);
    }

    /// <summary>The identity of the template.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the template belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The code of the template: the name the house knows it by.</summary>
    public string Code { get; }

    /// <summary>The name of the template in Arabic.</summary>
    public string NameAr { get; private set; }

    /// <summary>The name of the template in English.</summary>
    public string NameEn { get; private set; }

    /// <summary>The kind of the file the template carries.</summary>
    public DocumentTemplateKind Kind { get; private set; }

    /// <summary>The level of sensitivity of the template (§4.5).</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>
    /// The state of the template (D17).
    /// </summary>
    /// <remarks>
    /// The state is the **label** of the template and the caller may set it: a template
    /// that is retired is <c>deprecated</c>. The state that guards the rendering is the
    /// state of the **version**: only a version that is <c>active</c> may be rendered,
    /// and the refusal of the render is <c>TEMPLATE_NOT_APPROVED</c>.
    /// </remarks>
    public DocumentTemplateStatus Status { get; private set; }

    /// <summary>
    /// The version that may be rendered, when one was approved.
    /// </summary>
    public Guid? ActiveVersionId { get; private set; }

    /// <summary>The officer who created the template.</summary>
    public string CreatedBy { get; }

    /// <summary>The moment the template was created.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>The moment the template was changed for the last time.</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// The token of the row: a write that lost the race against another request is
    /// refused instead of overwriting the change of the other one.
    /// </summary>
    public int RowVersion { get; private set; }

    /// <summary>
    /// The hash of the content of the template: the version of the record, the one that
    /// travels in the <c>ETag</c> header.
    /// </summary>
    public string ContentSha256 { get; private set; }

    /// <summary>
    /// Creates a template.
    /// </summary>
    /// <remarks>
    /// The identity of the template is minted here and not by the caller: the domain
    /// mints the identity of everything it owns.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The code or one of the names is empty, or one of them is too long.
    /// </exception>
    public static DocumentTemplate Create(
        string tenantId,
        string code,
        string nameAr,
        string nameEn,
        DocumentTemplateKind kind,
        CorrespondenceClassification classification,
        string createdBy,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(createdBy);

        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("A template needs a code.", nameof(code));
        }

        if (code.Trim().Length > DocumentTemplatePolicy.CodeMaxLength)
        {
            throw new ArgumentException(
                $"The code of a template is at most {DocumentTemplatePolicy.CodeMaxLength} characters long.",
                nameof(code));
        }

        if (string.IsNullOrWhiteSpace(nameAr))
        {
            throw new ArgumentException("A template needs a name in Arabic.", nameof(nameAr));
        }

        if (string.IsNullOrWhiteSpace(nameEn))
        {
            throw new ArgumentException("A template needs a name in English.", nameof(nameEn));
        }

        if (nameAr.Trim().Length > DocumentTemplatePolicy.NameMaxLength)
        {
            throw new ArgumentException(
                $"The name of a template is at most {DocumentTemplatePolicy.NameMaxLength} characters long.",
                nameof(nameAr));
        }

        if (nameEn.Trim().Length > DocumentTemplatePolicy.NameMaxLength)
        {
            throw new ArgumentException(
                $"The name of a template is at most {DocumentTemplatePolicy.NameMaxLength} characters long.",
                nameof(nameEn));
        }

        return new DocumentTemplate(
            Guid.NewGuid(),
            tenantId.Trim(),
            code.Trim(),
            nameAr.Trim(),
            nameEn.Trim(),
            kind,
            classification,
            DocumentTemplateStatus.Draft,
            null,
            createdBy.Trim(),
            now,
            now,
            0);
    }

    /// <summary>
    /// The row of the template, as it comes back from the store.
    /// </summary>
    public static DocumentTemplate Restore(
        Guid id,
        string tenantId,
        string code,
        string nameAr,
        string nameEn,
        DocumentTemplateKind kind,
        CorrespondenceClassification classification,
        DocumentTemplateStatus status,
        Guid? activeVersionId,
        string createdBy,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        int rowVersion) =>
        new(
            id,
            tenantId,
            code,
            nameAr,
            nameEn,
            kind,
            classification,
            status,
            activeVersionId,
            createdBy,
            createdAtUtc,
            updatedAtUtc,
            rowVersion);

    /// <summary>
    /// The template is changed: its names and its state move with it.
    /// </summary>
    /// <remarks>
    /// A field that is not named is a field that is not written (D41): the change names
    /// the fields it changes.
    /// <para>
    /// The **level never goes down** (§4.5): the level of the template is not a field of
    /// the change at all, so it cannot be lowered. A template that was created as
    /// <c>Secret</c> stays <c>Secret</c> for ever.
    /// </para>
    /// <para>
    /// A retired template is retired **for good**: there is no way back, and a change that
    /// would wake it up is refused.
    /// </para>
    /// </remarks>
    /// <exception cref="DomainConflictException">
    /// The template is retired and the change would wake it up, or the change would make
    /// a template without an approved version active.
    /// </exception>
    public void Change(
        string? nameAr,
        string? nameEn,
        DocumentTemplateStatus? status,
        DateTimeOffset now)
    {
        if (Status == DocumentTemplateStatus.Deprecated &&
            status is { } wanted &&
            wanted != DocumentTemplateStatus.Deprecated)
        {
            throw new DomainConflictException(
                "A template that is retired is retired for good, and it cannot be woken up.");
        }

        // The state and the flag are one fact: a template that is labelled active is a
        // template that has a version that may be rendered. A template without an
        // approved version may not be labelled active, or the studio would show a
        // template that may not be rendered.
        if (status == DocumentTemplateStatus.Active && ActiveVersionId is null)
        {
            throw new DomainConflictException(
                "A template may only be active when it has a version that was approved.");
        }

        // The state follows the versions: a template that has a version that was approved
        // is active (or retired), and a change that calls it a draft would leave the
        // version that may be rendered behind a state that says there is none.
        if (status is { } wantedState &&
            ActiveVersionId is not null &&
            wantedState is DocumentTemplateStatus.Draft or DocumentTemplateStatus.PendingApproval)
        {
            throw new DomainConflictException(
                "The state of a template follows its versions: a template that has a version that was approved is neither a draft nor waiting for an approval.");
        }

        if (!string.IsNullOrWhiteSpace(nameAr))
        {
            if (nameAr.Trim().Length > DocumentTemplatePolicy.NameMaxLength)
            {
                throw new ArgumentException(
                    $"The name of a template is at most {DocumentTemplatePolicy.NameMaxLength} characters long.",
                    nameof(nameAr));
            }

            NameAr = nameAr.Trim();
        }

        if (!string.IsNullOrWhiteSpace(nameEn))
        {
            if (nameEn.Trim().Length > DocumentTemplatePolicy.NameMaxLength)
            {
                throw new ArgumentException(
                    $"The name of a template is at most {DocumentTemplatePolicy.NameMaxLength} characters long.",
                    nameof(nameEn));
            }

            NameEn = nameEn.Trim();
        }

        if (status is { } newStatus)
        {
            Status = newStatus;
        }

        UpdatedAtUtc = now;
        RecomputeTheHash();
    }

    /// <summary>
    /// A version of the template waits for the approval of somebody else: the template
    /// waits with it.
    /// </summary>
    /// <remarks>
    /// A template that has an approved version keeps it: the version that waits does not
    /// take the template away from the one that may be rendered.
    /// </remarks>
    /// <exception cref="DomainConflictException">
    /// The template is retired: a retired template gets no new version.
    /// </exception>
    public void SubmitVersion(DateTimeOffset now)
    {
        if (Status == DocumentTemplateStatus.Deprecated)
        {
            throw new DomainConflictException(
                "A template that is retired is retired for good, and it gets no new version.");
        }

        if (ActiveVersionId is null)
        {
            Status = DocumentTemplateStatus.PendingApproval;
        }

        UpdatedAtUtc = now;
        RecomputeTheHash();
    }

    /// <summary>
    /// A version of the template was approved: the template names the version that may
    /// be rendered (D17).
    /// </summary>
    /// <remarks>
    /// The versions are append-only: the version that was active stays in the store and
    /// stays immutable, and the template names the other one. The answer of the approval
    /// carries the version that was approved, and the template carries the id of it.
    /// <para>
    /// A retired template is retired <strong>for good</strong>: the approval of a version
    /// that was written before the retirement does not wake it up. The version waits for
    /// ever, and the template stays retired.
    /// </para>
    /// </remarks>
    /// <exception cref="DomainConflictException">
    /// The template is retired: a retired template is never woken up.
    /// </exception>
    public void ActivateVersion(Guid versionId, DateTimeOffset now)
    {
        EnsureTheTemplateIsNotRetired();

        ActiveVersionId = versionId;
        Status = DocumentTemplateStatus.Active;
        UpdatedAtUtc = now;
        RecomputeTheHash();
    }

    /// <summary>
    /// A version of the template was refused: the template keeps the version it may
    /// render, and it waits for another version when it has none.
    /// </summary>
    /// <remarks>
    /// A retired template is retired <strong>for good</strong>: the refusal of a version
    /// does not turn a retired template back into a draft.
    /// </remarks>
    /// <exception cref="DomainConflictException">
    /// The template is retired: a retired template is never woken up.
    /// </exception>
    public void RefuseVersion(DateTimeOffset now)
    {
        EnsureTheTemplateIsNotRetired();

        if (ActiveVersionId is null)
        {
            Status = DocumentTemplateStatus.Draft;
        }

        UpdatedAtUtc = now;
        RecomputeTheHash();
    }

    /// <summary>
    /// A retired template stays retired: nothing that happens to its versions wakes it up.
    /// </summary>
    /// <exception cref="DomainConflictException">
    /// The template is retired.
    /// </exception>
    private void EnsureTheTemplateIsNotRetired()
    {
        if (Status == DocumentTemplateStatus.Deprecated)
        {
            throw new DomainConflictException(
                "A template that is retired is retired for good, and it cannot be woken up.");
        }
    }

    /// <summary>
    /// The content of the template is the one the caller held: the hash the caller read
    /// is the hash the template carries.
    /// </summary>
    /// <remarks>
    /// A caller that sends no hash writes the template it holds — the precondition is the
    /// caller's business — and a caller that sends a hash that does not match is refused,
    /// so two callers that read the same template do not overwrite each other.
    /// </remarks>
    /// <exception cref="TemplateContentChangedException">
    /// The content of the template moved since the caller read it.
    /// </exception>
    public void EnsureContentIs(string? expectedSha256)
    {
        if (string.IsNullOrWhiteSpace(expectedSha256))
        {
            return;
        }

        if (!string.Equals(expectedSha256.Trim(), ContentSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new TemplateContentChangedException(expectedSha256.Trim(), ContentSha256);
        }
    }

    /// <summary>Whether the template is retired.</summary>
    public bool IsDeprecated => Status == DocumentTemplateStatus.Deprecated;

    /// <summary>Whether the template may be rendered: it is active and it names a version.</summary>
    public bool IsRenderable => Status == DocumentTemplateStatus.Active && ActiveVersionId is not null;

    /// <summary>The aggregate learns the token of the row it was written with.</summary>
    public void AcceptRowVersion(int rowVersion) => RowVersion = rowVersion;

    /// <summary>
    /// The hash of the content of the template moves with the content: the version of
    /// the record is the version of the content.
    /// </summary>
    private void RecomputeTheHash() =>
        ContentSha256 = DocumentTemplateContentHash.Of(Code, NameAr, NameEn, Kind, Status, ActiveVersionId);
}
