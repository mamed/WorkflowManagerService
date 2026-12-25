using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Ocr;

namespace WorkflowManager.Application.Ocr;

/// <summary>
/// The job of the OCR, as the contract of the CMS carries it.
/// </summary>
public sealed record OcrJobView(
    Guid Id,
    Guid CorrespondenceId,
    Guid AttachmentId,
    string Status,
    int? PagesTotal,
    int PagesDone,
    bool QualityOk,
    string? ErrorCode,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    /// <summary>
    /// The job, as it is read out of the row.
    /// </summary>
    public static OcrJobView Of(OcrJob job) =>
        new(
            job.Id,
            job.CorrespondenceId,
            job.AttachmentId,
            job.Status.ToWire(),
            job.PagesTotal,
            job.PagesDone,
            job.QualityOk,
            job.ErrorCode?.ToWire(),
            job.CreatedAtUtc,
            job.UpdatedAtUtc);
}

/// <summary>
/// One page that was read, as the contract of the CMS carries it.
/// </summary>
public sealed record OcrPageView(
    Guid OcrJobId,
    int PageNo,
    string Text,
    double Confidence,
    string Language,
    string Classification)
{
    /// <summary>
    /// The page, as it is read out of the row.
    /// </summary>
    public static OcrPageView Of(OcrPage page) =>
        new(
            page.OcrJobId,
            page.PageNo,
            page.Text,
            page.Confidence,
            page.Language,
            page.Classification.ToWire());
}

/// <summary>
/// The row of the index, as the contract of the CMS carries it.
/// </summary>
public sealed record OcrIndexEntryView(
    Guid Id,
    Guid CorrespondenceId,
    Guid AttachmentId,
    int PageNo,
    string Classification)
{
    /// <summary>
    /// The row, as it is read out of the row of the store.
    /// </summary>
    public static OcrIndexEntryView Of(OcrIndexEntry entry) =>
        new(
            entry.Id,
            entry.CorrespondenceId,
            entry.AttachmentId,
            entry.PageNo,
            entry.Classification.ToWire());
}

/// <summary>
/// The level of sensitivity, as the contract of the CMS carries it.
/// </summary>
public static class OcrClassifications
{
    /// <summary>
    /// Reads the level of sensitivity out of the name the contract carries.
    /// </summary>
    /// <exception cref="ValidationException">The name is not a level of the contract.</exception>
    public static CorrespondenceClassification Read(string? value) =>
        CorrespondenceClassifications.TryParse(value, out var classification)
            ? classification
            : throw new ValidationException(
            [
                new ValidationFailure(
                    "classification",
                    "The level of sensitivity is one of Normal, Secret or Restricted."),
            ]);
}
