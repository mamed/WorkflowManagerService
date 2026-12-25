using WorkflowManager.Core.Ocr;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the jobs of the OCR of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction, so the job and the record of its movement land together.
/// </remarks>
public interface IOcrJobRepository
{
    /// <summary>
    /// The job of the OCR, or nothing when there is none.
    /// </summary>
    Task<OcrJob?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// The jobs of a tenant, newest first.
    /// </summary>
    /// <param name="tenantId">The tenant the jobs belong to.</param>
    /// <param name="status">
    /// The state the jobs are in, when the caller asks for one state only.
    /// </param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    Task<IReadOnlyList<OcrJob>> ListAsync(
        string tenantId,
        OcrJobStatus? status,
        CancellationToken cancellationToken);

    /// <summary>
    /// The jobs that are still waiting or still working, and that are older than the
    /// moment that is given.
    /// </summary>
    /// <remarks>
    /// The list crosses the tenants on purpose: the sweeper is the work of the
    /// deployment and it closes the jobs of every tenant of the platform.
    /// </remarks>
    Task<IReadOnlyList<OcrJob>> ListStaleAsync(
        DateTimeOffset olderThanUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a job. The unit of work commits it.
    /// </summary>
    Task AddAsync(OcrJob job, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the row of a job that changed. The unit of work commits it.
    /// </summary>
    Task UpdateAsync(OcrJob job, CancellationToken cancellationToken);
}
