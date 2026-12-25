using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Ocr;

/// <summary>
/// One page that was read from an attachment.
/// </summary>
/// <remarks>
/// The row is the one of Annex B of the CMS: <c>ocr_pages</c>. The page carries its own
/// classification, taken from the attachment it came from, and the confidence the
/// engine of the OCR reported. A page is stored whatever its confidence — the threshold
/// decides whether the classification by the AI runs, not whether the text is kept.
/// </remarks>
public sealed class OcrPage
{
    private OcrPage(
        Guid ocrJobId,
        string tenantId,
        int pageNo,
        string text,
        double confidence,
        string language,
        CorrespondenceClassification classification)
    {
        OcrJobId = ocrJobId;
        TenantId = tenantId;
        PageNo = pageNo;
        Text = text;
        Confidence = confidence;
        Language = language;
        Classification = classification;
    }

    /// <summary>The job the page belongs to.</summary>
    public Guid OcrJobId { get; }

    /// <summary>The tenant the page belongs to.</summary>
    public string TenantId { get; }

    /// <summary>The number of the page inside the attachment, starting at 1.</summary>
    public int PageNo { get; }

    /// <summary>The text of the page.</summary>
    public string Text { get; }

    /// <summary>The confidence of the engine of the OCR for this page.</summary>
    public double Confidence { get; }

    /// <summary>The language the page was read as.</summary>
    public string Language { get; }

    /// <summary>The level of sensitivity the page carries.</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>
    /// Reads a page.
    /// </summary>
    /// <param name="ocrJobId">The job the page belongs to.</param>
    /// <param name="tenantId">The tenant the page belongs to.</param>
    /// <param name="pageNo">The number of the page inside the attachment.</param>
    /// <param name="text">The text of the page.</param>
    /// <param name="confidence">The confidence of the engine of the OCR.</param>
    /// <param name="language">The language the page was read as.</param>
    /// <param name="classification">The level of sensitivity the page carries.</param>
    /// <exception cref="ArgumentException">
    /// The page is not a page: its number is below one, its text is not there, or its
    /// confidence is outside of the scale of a probability.
    /// </exception>
    public static OcrPage Create(
        Guid ocrJobId,
        string tenantId,
        int pageNo,
        string text,
        double confidence,
        string language,
        CorrespondenceClassification classification)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        if (ocrJobId == Guid.Empty)
        {
            throw new ArgumentException(
                "The job of the page is required.",
                nameof(ocrJobId));
        }

        if (pageNo < 1)
        {
            throw new ArgumentException(
                "The number of a page starts at 1.",
                nameof(pageNo));
        }

        if (confidence is < 0 or > 1)
        {
            throw new ArgumentException(
                "The confidence of a page is a probability.",
                nameof(confidence));
        }

        return new OcrPage(
            ocrJobId,
            tenantId.Trim(),
            pageNo,
            text ?? string.Empty,
            confidence,
            language?.Trim() ?? string.Empty,
            classification);
    }

    /// <summary>
    /// Reads a page back out of the row it was written on.
    /// </summary>
    public static OcrPage Restore(
        Guid ocrJobId,
        string tenantId,
        int pageNo,
        string text,
        double confidence,
        string language,
        CorrespondenceClassification classification) =>
        new(
            ocrJobId,
            tenantId,
            pageNo,
            text,
            confidence,
            language,
            classification);
}
