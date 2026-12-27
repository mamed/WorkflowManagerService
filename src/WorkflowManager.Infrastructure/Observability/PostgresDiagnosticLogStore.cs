using Npgsql;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// The store of the diagnostic logs, over PostgreSQL.
/// </summary>
/// <remarks>
/// The store removes the logs that are too old to keep, and it does it with the
/// connection of the maintenance: removing a log is a write of the platform and not of
/// the sink, and the role of the sink may only write into the logs and read them.
/// </remarks>
public sealed class PostgresDiagnosticLogStore(DiagnosticLogConnection connection) : IDiagnosticLogStore
{
    /// <summary>How many expired rows are removed per batch.</summary>
    public const int DefaultBatchSize = 5000;

    public async Task<int> RemoveOlderThanAsync(DateTime cutoffUtc, CancellationToken cancellationToken)
    {
        await using var database = new NpgsqlConnection(connection.MaintenanceConnectionString);

        await database.OpenAsync(cancellationToken);

        return await RemoveInBatchesAsync(
            async token =>
            {
                await using var command = database.CreateCommand();

                // Delete in bounded batches using ctid (the table has no primary key) so large
                // backlogs do not hold long-lived row locks or spike WAL growth.
                command.CommandText = $"""
                    DELETE FROM {DiagnosticLogTable.QualifiedName}
                    WHERE ctid IN (
                        SELECT ctid FROM {DiagnosticLogTable.QualifiedName}
                        WHERE "timestamp" < @cutoff
                        LIMIT @batchSize
                    );
                    """;

                command.Parameters.AddWithValue("cutoff", cutoffUtc);
                command.Parameters.AddWithValue("batchSize", DefaultBatchSize);

                return await command.ExecuteNonQueryAsync(token);
            },
            cancellationToken);
    }

    /// <summary>
    /// The loop of the batches: one round at a time, until a round removes less than a
    /// whole batch.
    /// </summary>
    /// <remarks>
    /// The loop is the part of the removal that the token governs: the token is read
    /// before every round, so a removal that is cancelled stops between two rounds and
    /// leaves no half-removed batch behind - the round that was cancelled is one
    /// statement, and a statement that is cancelled removes nothing.
    /// </remarks>
    internal static async Task<int> RemoveInBatchesAsync(
        Func<CancellationToken, Task<int>> removeOneBatch,
        CancellationToken cancellationToken)
    {
        var totalRemoved = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var removed = await removeOneBatch(cancellationToken);
            totalRemoved += removed;

            if (removed < DefaultBatchSize)
            {
                break;
            }
        }

        return totalRemoved;
    }
}
