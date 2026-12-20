namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The store of the diagnostic logs of the platform.
/// </summary>
/// <remarks>
/// The diagnostic logs are not part of the domain: they are the trail of the platform
/// itself, and they live in a table of their own. The store is the port of that table, so
/// the job that keeps the table from growing for ever does not have to know how it is
/// written.
/// </remarks>
public interface IDiagnosticLogStore
{
    /// <summary>
    /// Removes the logs that are older than the given moment.
    /// </summary>
    /// <param name="cutoffUtc">The moment before which a log is too old to keep.</param>
    /// <param name="cancellationToken">The token of the caller.</param>
    /// <returns>How many logs were removed.</returns>
    Task<int> RemoveOlderThanAsync(DateTime cutoffUtc, CancellationToken cancellationToken);
}
