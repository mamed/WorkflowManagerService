using WorkflowManager.Core.Ocr;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the index of the clean text of the OCR of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction.
/// </remarks>
public interface IOcrIndexRepository
{
    /// <summary>
    /// Writes a row of the index, replacing the row of the same page.
    /// </summary>
    Task UpsertAsync(OcrIndexEntry entry, CancellationToken cancellationToken);
}
