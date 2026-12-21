using Npgsql;
using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// The store of the diagnostic logs, over PostgreSQL.
/// </summary>
/// <remarks>
/// The store writes to the table of the logs with the connection of the logs, not with the
/// connection of the platform: a deployment may keep the trail of the platform in a
/// database of its own, and the logs of a deployment that does not live in the database of
/// the platform live in neither.
/// </remarks>
public sealed class PostgresDiagnosticLogStore(DiagnosticLogConnection connection) : IDiagnosticLogStore
{
    /// <summary>How many expired rows are removed per batch.</summary>
    public const int DefaultBatchSize = 5000;

    public async Task<int> RemoveOlderThanAsync(DateTime cutoffUtc, CancellationToken cancellationToken)
    {
        await using var database = new NpgsqlConnection(connection.ConnectionString);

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
