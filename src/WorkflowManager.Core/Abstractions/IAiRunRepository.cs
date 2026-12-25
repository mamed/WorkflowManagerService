using WorkflowManager.Core.Ai;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the links between the runs of the AI and the items they were made for.
/// </summary>
/// <remarks>
/// The table is the one of the Correspondence Management System (Annex B): the platform
/// stores it and serves it. The store never commits: the unit of work commits the whole
/// request in one transaction.
/// </remarks>
public interface IAiRunRepository
{
    /// <summary>
    /// The run, or nothing when there is none.
    /// </summary>
    Task<AiRun?> FindAsync(string runId, string tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// The runs of a tenant, newest first.
    /// </summary>
    Task<IReadOnlyList<AiRun>> ListAsync(
        string tenantId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a run. The unit of work commits it.
    /// </summary>
    Task AddAsync(AiRun run, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the row of a run that changed. The unit of work commits it.
    /// </summary>
    Task UpdateAsync(AiRun run, CancellationToken cancellationToken);
}
