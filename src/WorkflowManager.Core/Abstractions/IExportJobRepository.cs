using WorkflowManager.Core.Exports;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the export jobs of the CMS.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System: the platform schedules the
/// jobs and serves them, and the backend-for-frontend claims and reports them. The store
/// never commits: the unit of work commits the whole request in one transaction, so the job
/// and the record of its movement land together.
/// </remarks>
public interface IExportJobRepository
{
    /// <summary>
    /// The export job, or nothing when there is none. The job of another tenant is not
    /// there for the caller, so it is answered with nothing and not with a refusal that
    /// would say it is hidden.
    /// </summary>
    Task<ExportJob?> FindAsync(Guid id, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// The export jobs of a tenant, newest first.
    /// </summary>
    Task<IReadOnlyList<ExportJob>> ListAsync(
        string tenantId,
        ExportJobStatus? status,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a job that was scheduled. The unit of work commits it.
    /// </summary>
    Task AddAsync(ExportJob job, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the row of a job that changed. The unit of work commits it.
    /// </summary>
    Task UpdateAsync(ExportJob job, CancellationToken cancellationToken);
}
