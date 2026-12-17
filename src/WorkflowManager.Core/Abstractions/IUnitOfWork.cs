namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Commits the changes of one request. The repositories track changes but never commit, so
/// the state change, the audit record and the outbox message of one request land in a
/// single transaction.
/// </summary>
public interface IUnitOfWork
{
    Task CommitAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Writes the changes that are tracked so far, without ending the transaction.
    /// </summary>
    /// <remarks>
    /// The write is how a request finds out that it lost the race against another one:
    /// the row of the workflow carries a token, and the database refuses the write of a
    /// request that works on a row another request has changed. A request that drives the
    /// engine writes its row first, so it never drives a workflow that another request has
    /// already moved on.
    /// </remarks>
    Task FlushAsync(CancellationToken cancellationToken);
}
