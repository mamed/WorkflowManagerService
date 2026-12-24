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

        var totalRemoved = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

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

            var removed = await command.ExecuteNonQueryAsync(cancellationToken);
            totalRemoved += removed;

            if (removed < DefaultBatchSize)
            {
                break;
            }
        }

        return totalRemoved;
    }
}
