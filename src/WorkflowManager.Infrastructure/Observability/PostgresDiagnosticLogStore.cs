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
    public async Task<int> RemoveOlderThanAsync(DateTime cutoffUtc, CancellationToken cancellationToken)
    {
        await using var database = new NpgsqlConnection(connection.ConnectionString);

        await database.OpenAsync(cancellationToken);

        await using var command = database.CreateCommand();

        // The moment of the event is the column the sink writes, and it is the one the
        // retention is measured by: a log that is too old to keep is one that was written
        // before the cutoff.
        command.CommandText = $"""
            DELETE FROM {DiagnosticLogTable.QualifiedName}
            WHERE "timestamp" < @cutoff;
            """;

        command.Parameters.AddWithValue("cutoff", cutoffUtc);

        return await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
