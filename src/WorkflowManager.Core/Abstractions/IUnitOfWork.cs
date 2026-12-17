namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Commits the changes of one request. The repositories track changes but never commit, so
/// the state change, the audit record and the outbox message of one request land in a
/// single transaction.
/// </summary>
public interface IUnitOfWork
{
    Task CommitAsync(CancellationToken cancellationToken);
}
