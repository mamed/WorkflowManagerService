using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Ocr;

/// <summary>
/// One page of the clean text that the index of the CMS carries.
/// </summary>
/// <remarks>
/// The row is the one of Annex B of the CMS: <c>ocr_search_index</c>. The row carries
/// the classification of the page beside its text, because a row without it could not
/// be left out of a shared answer: the index holds only the text whose classification
/// the caller may see (§4.5).
/// <para>
/// The text that reaches the index is the **clean** text — the output of the OCR with
/// the envelope of the scan removed — and nothing else is indexed.
/// </para>
/// </remarks>
public sealed class OcrIndexEntry
{
    private OcrIndexEntry(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        Guid attachmentId,
        int pageNo,
        string text,
        CorrespondenceClassification classification,
        DateTimeOffset updatedAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        CorrespondenceId = correspondenceId;
        AttachmentId = attachmentId;
        PageNo = pageNo;
        Text = text;
        Classification = classification;
        UpdatedAtUtc = updatedAtUtc;
    }

    /// <summary>The identity of the row of the index.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the row belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The item the page belongs to.</summary>
    public Guid CorrespondenceId { get; }

    /// <summary>The attachment the page came from.</summary>
    public Guid AttachmentId { get; }

    /// <summary>The number of the page inside the attachment.</summary>
    public int PageNo { get; }

    /// <summary>The clean text of the page.</summary>
    public string Text { get; }

    /// <summary>The level of sensitivity the row carries.</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>When the row was written.</summary>
    public DateTimeOffset UpdatedAtUtc { get; }

    /// <summary>
    /// Reads a row of the index.
    /// </summary>
    /// <param name="id">The identity of the row.</param>
    /// <param name="tenantId">The tenant the row belongs to.</param>
    /// <param name="correspondenceId">The item the page belongs to.</param>
    /// <param name="attachmentId">The attachment the page came from.</param>
    /// <param name="pageNo">The number of the page inside the attachment.</param>
    /// <param name="text">The clean text of the page.</param>
    /// <param name="classification">The level of sensitivity the row carries.</param>
    /// <param name="now">When the row is written.</param>
    /// <exception cref="ArgumentException">The row is not a row of the index.</exception>
    public static OcrIndexEntry Create(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        Guid attachmentId,
        int pageNo,
        string text,
        CorrespondenceClassification classification,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        if (correspondenceId == Guid.Empty)
        {
            throw new ArgumentException(
                "The correspondence is required.",
                nameof(correspondenceId));
        }

        if (attachmentId == Guid.Empty)
        {
            throw new ArgumentException(
                "The attachment is required.",
                nameof(attachmentId));
        }

        if (pageNo < 1)
        {
            throw new ArgumentException(
                "The number of a page starts at 1.",
                nameof(pageNo));
        }

        return new OcrIndexEntry(
            id,
            tenantId.Trim(),
            correspondenceId,
            attachmentId,
            pageNo,
            text ?? string.Empty,
            classification,
            now);
    }

    /// <summary>
    /// Whether the row may be placed in the index that the callers share.
    /// </summary>
    /// <remarks>
    /// A row of a <see cref="CorrespondenceClassification.Secret"/> or of a
    /// <see cref="CorrespondenceClassification.Restricted"/> page is left out of the
    /// shared index: it is served only to a cleared user who asks for it explicitly on
    /// that call (§4.5).
    /// </remarks>
    public bool IsShared =>
        Classification is CorrespondenceClassification.Normal;

    /// <summary>
    /// Reads a row of the index back out of the row it was written on.
    /// </summary>
    public static OcrIndexEntry Restore(
        Guid id,
        string tenantId,
        Guid correspondenceId,
        Guid attachmentId,
        int pageNo,
        string text,
        CorrespondenceClassification classification,
        DateTimeOffset updatedAtUtc) =>
        new(
            id,
            tenantId,
            correspondenceId,
            attachmentId,
            pageNo,
            text,
            classification,
            updatedAtUtc);
}
