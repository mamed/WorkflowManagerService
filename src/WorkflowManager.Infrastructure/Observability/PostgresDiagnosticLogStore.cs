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

        // The size of the batch is one number: the statement that removes a batch and
        // the round that ends the removal are two sides of it.
        var batchSize = DefaultBatchSize;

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
                command.Parameters.AddWithValue("batchSize", batchSize);

                return await command.ExecuteNonQueryAsync(token);
            },
            batchSize,
            cancellationToken);
    }

    /// <summary>
    /// The loop of the batches: one round at a time, until a round removes less than a
    /// whole batch.
    /// </summary>
    /// <remarks>
    /// The loop is the part of the removal that the token governs: the token is read
    /// before every round, so a removal that is cancelled stops between two rounds and
    /// leaves no half-removed batch behind - the round is one statement, and a
    /// statement either commits or does not.
    /// <para>
    /// The size of the batch is given to the loop and not read from the store: the round
    /// that removes a whole batch and the round that ends the removal are two sides of
    /// one number, and a number that lives in two places is a number that drifts.
    /// </para>
    /// </remarks>
    internal static async Task<int> RemoveInBatchesAsync(
        Func<CancellationToken, Task<int>> removeOneBatch,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var totalRemoved = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var removed = await removeOneBatch(cancellationToken);
            totalRemoved += removed;

            if (removed < batchSize)
            {
                break;
            }
        }

        return totalRemoved;
    }
}
