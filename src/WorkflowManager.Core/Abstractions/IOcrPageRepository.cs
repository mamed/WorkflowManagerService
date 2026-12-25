using WorkflowManager.Core.Ocr;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the pages that were read from an attachment.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction, so the pages of a job and the state of the job land
/// together.
/// </remarks>
public interface IOcrPageRepository
{
    /// <summary>
    /// The pages of a job, in the order of their number.
    /// </summary>
    Task<IReadOnlyList<OcrPage>> ListAsync(
        Guid ocrJobId,
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a page, replacing the page of the same number.
    /// </summary>
    /// <remarks>
    /// The write is an **upsert** on <c>(ocr_job_id, page_no)</c>: the same job may be
    /// relayed again, and the pages are then replaced rather than duplicated.
    /// </remarks>
    Task UpsertAsync(OcrPage page, CancellationToken cancellationToken);
}
