using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Commits the changes tracked by the repositories of the current request.
/// </summary>
/// <remarks>
/// The write of a request that drives the engine happens before the engine is driven, so
/// the write opens a transaction of its own. The transaction stays open until the request
/// commits: a request that does not go through leaves nothing behind - not even the row it
/// wrote on the way.
/// </remarks>
public sealed class UnitOfWork(WorkflowManagerDbContext context) : IUnitOfWork, IAsyncDisposable, IDisposable
{
    private IDbContextTransaction? _transaction;

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        await SaveAsync(cancellationToken);

        if (_transaction is null)
        {
            return;
        }

        await _transaction.CommitAsync(cancellationToken);
        await _transaction.DisposeAsync();
        _transaction = null;
    }

    /// <summary>
    /// Writes the changes that are tracked so far, without ending the transaction.
    /// </summary>
    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        // The write happens inside the transaction of the request, so a request that fails
        // after the write leaves the row unwritten.
        _transaction ??= await context.Database.BeginTransactionAsync(cancellationToken);

        await SaveAsync(cancellationToken);
    }

    /// <summary>
    /// Undoes the write of a request that did not commit.
    /// </summary>
    /// <remarks>
    /// The unit of work is scoped, so the container disposes it when the request's scope
    /// ends. A request that committed has no transaction left, and a request that failed
    /// has one that is rolled back here.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        if (_transaction is null)
        {
            return;
        }

        await _transaction.RollbackAsync();
        await _transaction.DisposeAsync();
        _transaction = null;
    }

    /// <summary>
    /// Undoes the write of a request that did not commit, for a host that disposes its
    /// scopes synchronously.
    /// </summary>
    public void Dispose()
    {
        if (_transaction is null)
        {
            return;
        }

        _transaction.Rollback();
        _transaction.Dispose();
        _transaction = null;

        GC.SuppressFinalize(this);
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException failure)
        {
            // The write lost the race against another request. It is refused instead of
            // overwriting the change of the other one.
            throw new WorkflowConcurrencyException(
                "The workflow was changed by another request while this one was working on it, " +
                "so the change was not written.",
                failure);
        }
        catch (DbUpdateException failure) when (IsUniqueViolation(failure))
        {
            // The write broke a rule of the database that the request could not have
            // known: two requests published the same key at the same time. It is a
            // conflict, and not a failure of the platform.
            throw new WorkflowConcurrencyException(
                "The write broke a uniqueness rule of the database, so it was not written.",
                failure);
        }
    }

    /// <summary>
    /// Whether the write broke a uniqueness rule of the database.
    /// </summary>
    private static bool IsUniqueViolation(DbUpdateException failure) =>
        failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
