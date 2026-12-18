using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// Counts the commands the store receives, so a test can prove that a list is read with
/// one query and not with one query per row.
/// </summary>
public sealed class CountingCommandInterceptor : DbCommandInterceptor
{
    private int _commands;

    /// <summary>The commands the store received since the last reset.</summary>
    public int Commands => Volatile.Read(ref _commands);

    /// <summary>Forgets the commands that were counted so far.</summary>
    public void Reset() => Volatile.Write(ref _commands, 0);

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Interlocked.Increment(ref _commands);

        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _commands);

        return ValueTask.FromResult(result);
    }
}
