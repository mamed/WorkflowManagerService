using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Ocr;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

/// <summary>
/// The jobs of the OCR, between the row of the platform and the row of the domain.
/// </summary>
internal static class OcrMappings
{
    /// <summary>
    /// The job of the OCR.
    /// </summary>
    public static OcrJob ToDomain(this OcrJobEntity entity)
    {
        if (!OcrJobStatuses.TryParse(entity.Status, out var status))
        {
            throw new InvalidOperationException(
                $"The state of the job of the OCR '{entity.Status}' is not known.");
        }

        OcrErrorCode? errorCode = null;

        if (!string.IsNullOrWhiteSpace(entity.ErrorCode))
        {
            if (!OcrErrorCodes.TryParse(entity.ErrorCode, out var parsed))
            {
                throw new InvalidOperationException(
                    $"The reason of the failure '{entity.ErrorCode}' is not known.");
            }

            errorCode = parsed;
        }

        return OcrJob.Restore(
            entity.Id,
            entity.TenantId,
            entity.CorrespondenceId,
            entity.AttachmentId,
            status,
            entity.PagesTotal,
            entity.PagesDone,
            entity.QualityOk,
            errorCode,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);
    }

    /// <summary>
    /// Writes the row of the job of the OCR.
    /// </summary>
    public static void ApplyTo(this OcrJob job, OcrJobEntity entity)
    {
        entity.Id = job.Id;
        entity.TenantId = job.TenantId;
        entity.CorrespondenceId = job.CorrespondenceId;
        entity.AttachmentId = job.AttachmentId;
        entity.Status = job.Status.ToWire();
        entity.PagesTotal = job.PagesTotal;
        entity.PagesDone = job.PagesDone;
        entity.QualityOk = job.QualityOk;
        entity.ErrorCode = job.ErrorCode?.ToWire();
        entity.CreatedAtUtc = job.CreatedAtUtc;
        entity.UpdatedAtUtc = job.UpdatedAtUtc;
    }

    /// <summary>
    /// The page that was read.
    /// </summary>
    public static OcrPage ToDomain(this OcrPageEntity entity)
    {
        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of sensitivity '{entity.Classification}' is not known.");
        }

        return OcrPage.Restore(
            entity.OcrJobId,
            entity.TenantId,
            entity.PageNo,
            entity.Text,
            entity.Confidence,
            entity.Language,
            classification);
    }

    /// <summary>
    /// Writes the row of the page that was read.
    /// </summary>
    public static void ApplyTo(this OcrPage page, OcrPageEntity entity)
    {
        entity.OcrJobId = page.OcrJobId;
        entity.TenantId = page.TenantId;
        entity.PageNo = page.PageNo;
        entity.Text = page.Text;
        entity.Confidence = page.Confidence;
        entity.Language = page.Language;
        entity.Classification = page.Classification.ToWire();
    }

    /// <summary>
    /// The row of the index.
    /// </summary>
    public static OcrIndexEntry ToDomain(this OcrIndexEntryEntity entity)
    {
        if (!CorrespondenceClassifications.TryParse(entity.Classification, out var classification))
        {
            throw new InvalidOperationException(
                $"The level of sensitivity '{entity.Classification}' is not known.");
        }

        return OcrIndexEntry.Restore(
            entity.Id,
            entity.TenantId,
            entity.CorrespondenceId,
            entity.AttachmentId,
            entity.PageNo,
            entity.Text,
            classification,
            entity.UpdatedAtUtc);
    }

    /// <summary>
    /// Writes the row of the index.
    /// </summary>
    public static void ApplyTo(this OcrIndexEntry entry, OcrIndexEntryEntity entity)
    {
        entity.Id = entry.Id;
        entity.TenantId = entry.TenantId;
        entity.CorrespondenceId = entry.CorrespondenceId;
        entity.AttachmentId = entry.AttachmentId;
        entity.PageNo = entry.PageNo;
        entity.Text = entry.Text;
        entity.Classification = entry.Classification.ToWire();
        entity.UpdatedAtUtc = entry.UpdatedAtUtc;
    }
}
