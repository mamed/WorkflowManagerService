using Microsoft.Extensions.Logging;
using Npgsql;

namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// Brings the table of the diagnostic logs up, so the sink only has to write into it.
/// </summary>
/// <remarks>
/// The sink created the table on its own, and the statement that creates a table needs a
/// privilege on the schema - a role that may only write to the logs could not write to
/// them at all, and every log was lost without a word. The platform brings the table up
/// instead, and the sink writes into a table that is there.
///
/// A deployment that may not create the table creates it itself - the DDL is written down
/// in <see cref="DiagnosticLogTable.CreateTableSql"/> - and the platform finds the table
/// there and leaves it alone. The role that writes the logs then needs nothing but
/// <c>INSERT</c>.
/// </remarks>
public sealed class DiagnosticLogTableProvisioner(
    DiagnosticLogConnection connection,
    ILogger<DiagnosticLogTableProvisioner> logger)
{
    /// <summary>
    /// Creates the table of the logs when it is missing.
    /// </summary>
    /// <remarks>
    /// A table that is there is left alone: the platform never changes the table of a
    /// deployment that keeps its own shape.
    /// </remarks>
    public async Task EnsureTableAsync(CancellationToken cancellationToken)
    {
        await using var database = new NpgsqlConnection(connection.ConnectionString);

        await database.OpenAsync(cancellationToken);

        if (!await EnsureSchemaAsync(database, cancellationToken))
        {
            return;
        }

        if (await ExistsAsync(database, cancellationToken))
        {
            return;
        }

        try
        {
            await using var command = database.CreateCommand();
            command.CommandText = DiagnosticLogTable.CreateTableSql;

            await command.ExecuteNonQueryAsync(cancellationToken);

            logger.LogInformation(
                "The table {Table} of the diagnostic logs was created.",
                DiagnosticLogTable.QualifiedName);
        }
        catch (PostgresException failure) when (failure.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            // The role of the logs may not create the table. The logs are then written by
            // a deployment that brings the table up itself, and the role needs nothing
            // but the right to write into it.
            logger.LogWarning(
                failure,
                "The table {Table} of the diagnostic logs does not exist and the role of the logs may not create it. " +
                "Create it with the DDL of the platform, or give the role the right to create it; " +
                "until then every log is lost.",
                DiagnosticLogTable.QualifiedName);
        }
    }

    /// <summary>
    /// Creates the schema of the logs when it is missing.
    /// </summary>
    /// <remarks>
    /// The schema of the platform is created by the migrations of the platform, so the
    /// schema is there whenever the logs live in the database of the platform. A
    /// deployment that keeps the trail of the platform in a database of its own brings
    /// that schema up itself.
    /// </remarks>
    /// <returns>Whether the schema is there.</returns>
    private async Task<bool> EnsureSchemaAsync(NpgsqlConnection database, CancellationToken cancellationToken)
    {
        // The schema is looked up before it is created: a role that may only write to the
        // logs has no right to create a schema, and the statement that creates one would
        // fail on every start of a deployment that is already in order.
        if (await SchemaExistsAsync(database, cancellationToken))
        {
            return true;
        }

        try
        {
            await using var command = database.CreateCommand();
            command.CommandText = $"""CREATE SCHEMA IF NOT EXISTS "{DiagnosticLogTable.Schema}";""";

            await command.ExecuteNonQueryAsync(cancellationToken);

            return true;
        }
        catch (PostgresException failure) when (failure.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            logger.LogWarning(
                failure,
                "The schema {Schema} of the diagnostic logs may not be created by the role of the logs. " +
                "A deployment that keeps the trail of the platform in a database of its own creates the schema itself.",
                DiagnosticLogTable.Schema);

            return false;
        }
    }

    /// <summary>
    /// Whether the table of the logs is there.
    /// </summary>
    /// <remarks>
    /// The table is looked up in the catalogue of the server: a role that may write to the
    /// table may not read its rows, and the catalogue is the one place where the name of
    /// the table is a fact and not a privilege.
    /// </remarks>
    private static async Task<bool> ExistsAsync(NpgsqlConnection database, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand();

        command.CommandText = "SELECT to_regclass(@qualified) IS NOT NULL;";
        command.Parameters.AddWithValue("qualified", $"{DiagnosticLogTable.Schema}.{DiagnosticLogTable.Name}");

        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    /// <summary>
    /// Whether the schema of the logs is there.
    /// </summary>
    private static async Task<bool> SchemaExistsAsync(NpgsqlConnection database, CancellationToken cancellationToken)
    {
        await using var command = database.CreateCommand();

        command.CommandText = "SELECT to_regnamespace(@schema) IS NOT NULL;";
        command.Parameters.AddWithValue("schema", DiagnosticLogTable.Schema);

        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }
}
