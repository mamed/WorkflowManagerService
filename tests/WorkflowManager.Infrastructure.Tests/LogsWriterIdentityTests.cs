using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using WorkflowManager.Infrastructure.Observability;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The writer identity of the diagnostic logs (§4 of the specification of the CMS): the
/// logs are written by the <c>workflow_manager_logs</c> role, and that role writes the
/// logs and reads them and does nothing else.
/// </summary>
/// <remarks>
/// The grants of the role are proved by <c>DatabaseRoleMatrixTests</c>; this test proves
/// the identity operationally: the role writes a line of the trail and reads it back, and
/// it cannot change a line that was written. A trail that the writer can change is not a
/// trail, so the refusal of the change is part of the identity.
/// <para>
/// The identity is proved with a <c>change of role</c> and never with a credential: a
/// role in PostgreSQL belongs to the **cluster** and not to a database, and every
/// deployment of that cluster opens the connection of the sink of the logs with the
/// credential the deployment chose. A suite that sets the password of the role of the
/// logs silences the trail of every deployment of the cluster, and the deployment keeps
/// answering while its trail stops - the failure of the sink is a line on the error
/// stream of the container, and nobody reads it. The role is changed and its credential
/// is left alone, and the third test proves that the exercise of the identity does not
/// touch it.
/// <para>
/// The table of the logs is not emptied between the tests - it is not one of the tables a
/// reset empties - so a line of an earlier run can still be there. The test therefore
/// writes a line that carries a marker of its own and counts that marker, and it brings
/// the table up before it writes, so the test does not depend on the state a test that ran
/// before it left the table in.
/// </para>
/// </remarks>
public class LogsWriterIdentityTests
{
    /// <summary>The role the diagnostic logs are written with.</summary>
    private const string LogsRole = "workflow_manager_logs";

    [PostgresFact]
    public async Task The_logs_role_writes_the_logs_and_reads_them()
    {
        TestDatabase.EnsureReady();

        await ExerciseTheIdentityAsync();
    }

    [PostgresFact]
    public async Task The_logs_role_does_not_change_a_log_that_was_written()
    {
        TestDatabase.EnsureReady();
        await EnsureTheTableIsThere();
        await GrantTheRolesAsync();

        await using var connection = await OpenAsTheLogsRoleAsync();
        await AssertTheSessionRunsAsTheLogsRoleAsync(connection);

        // The role holds no UPDATE on the trail: a line that was written is not changed by
        // the writer of the logs, and the attempt is refused by the database.
        await using var update = connection.CreateCommand();
        update.CommandText = $"""
            UPDATE {DiagnosticLogTable.QualifiedName} SET "message" = 'changed'
            WHERE "message" = 'the line of the writer identity of the logs';
            """;

        var refusal = await Assert.ThrowsAnyAsync<PostgresException>(
            () => update.ExecuteNonQueryAsync());

        // The refusal is the refusal of a privilege, and not the absence of the table: the
        // table is there, and the role may not change what is in it.
        Assert.Equal("42501", refusal.SqlState);
    }

    /// <summary>
    /// The suite does not change the credential of the role of the logs.
    /// </summary>
    /// <remarks>
    /// The credential of a role belongs to the cluster, and a deployment that shares the
    /// cluster uses it: a suite that changes it silences the trail of that deployment
    /// while the deployment keeps answering. The exercise of the identity is the place
    /// where the credential used to change, and this test reads the credential of the role
    /// before it and after it and says that the two are the same.
    /// </remarks>
    [PostgresFact]
    public async Task The_suite_does_not_change_the_credential_of_the_role_of_the_logs()
    {
        TestDatabase.EnsureReady();

        var before = await ReadTheCredentialOfTheLogsRoleAsync();

        await ExerciseTheIdentityAsync();

        var after = await ReadTheCredentialOfTheLogsRoleAsync();

        Assert.Equal(before, after);
    }

    /// <summary>
    /// The exercise of the identity of the writer of the logs: the role writes a line of
    /// the trail, reads it back and is the role the trail is written by.
    /// </summary>
    private static async Task ExerciseTheIdentityAsync()
    {
        await EnsureTheTableIsThere();
        await GrantTheRolesAsync();

        // The marker of the line: the table of the logs is not emptied between the tests,
        // so a line of an earlier run would otherwise be counted as this one. The marker
        // makes the count a count of the line this test wrote and of no other.
        var line = $"the line of the writer identity of the logs {Guid.NewGuid()}";

        try
        {
            await using var connection = await OpenAsTheLogsRoleAsync();
            await AssertTheSessionRunsAsTheLogsRoleAsync(connection);

            // The role writes a line of the trail.
            await using var insert = connection.CreateCommand();
            insert.CommandText = $"""
                INSERT INTO {DiagnosticLogTable.QualifiedName}
                    ("message", "message_template", "level", "timestamp")
                VALUES (@line, @line, 2, now());
                """;
            insert.Parameters.AddWithValue("line", line);
            await insert.ExecuteNonQueryAsync();

            // The role reads it back: the writer of the logs is the reader of the logs.
            await using var select = connection.CreateCommand();
            select.CommandText = $"""
                SELECT count(*) FROM {DiagnosticLogTable.QualifiedName}
                WHERE "message" = @line;
                """;
            select.Parameters.AddWithValue("line", line);

            var count = Convert.ToInt32(await select.ExecuteScalarAsync());

            Assert.Equal(1, count);
        }
        finally
        {
            // The role of the logs may not remove a log - that is the work of the platform
            // - so the line is removed by the platform, and the table does not grow for
            // every run of the test.
            await RemoveTheLineAsync(line);
        }
    }

    /// <summary>
    /// A connection that runs as the role the logs are written with.
    /// </summary>
    /// <remarks>
    /// The connection is the connection of the owner of the database and the session
    /// changes into the role of the logs: the rights the exercise runs under are the
    /// rights of that role and not the rights of the owner, and the credential of the
    /// role is never touched.
    /// </remarks>
    private static async Task<NpgsqlConnection> OpenAsTheLogsRoleAsync()
    {
        var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        try
        {
            await SwitchToTheLogsRoleAsync(connection);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }

        return connection;
    }

    /// <summary>
    /// Changes the session into the role of the logs.
    /// </summary>
    /// <remarks>
    /// A session changes into a role it is a member of, and the owner of the database is
    /// the role that created the roles of the deployment, so it may hand itself the
    /// membership it needs. The membership is not a credential: the deployment opens its
    /// own connection with its own password, and a membership of the owner changes
    /// nothing of it.
    /// </remarks>
    private static async Task SwitchToTheLogsRoleAsync(NpgsqlConnection connection)
    {
        try
        {
            await SetTheRoleAsync(connection);
        }
        catch (PostgresException refusal) when (refusal.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            await GrantTheMembershipAsync(connection);
            await SetTheRoleAsync(connection);
        }
    }

    private static async Task SetTheRoleAsync(NpgsqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SET ROLE \"{LogsRole}\";";
        await command.ExecuteNonQueryAsync();
    }

    private static async Task GrantTheMembershipAsync(NpgsqlConnection connection)
    {
        var owner = await ReadTheCurrentUserAsync(connection);

        await using var command = connection.CreateCommand();
        command.CommandText = $"GRANT \"{LogsRole}\" TO \"{owner}\";";
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> ReadTheCurrentUserAsync(NpgsqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT current_user;";

        return (string)(await command.ExecuteScalarAsync()
            ?? throw new InvalidOperationException("The database named no user."));
    }

    /// <summary>
    /// Says that the session runs as the role of the logs and not as the owner of the
    /// database: the rights of the owner are the rights of a superuser, and a superuser
    /// may change a line of the trail.
    /// </summary>
    private static async Task AssertTheSessionRunsAsTheLogsRoleAsync(NpgsqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT current_user,
                   (SELECT rolsuper FROM pg_catalog.pg_roles WHERE rolname = current_user);
            """;

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "The session named no user.");

        Assert.Equal(LogsRole, reader.GetString(0));
        Assert.False(reader.GetBoolean(1));
    }

    /// <summary>
    /// Reads the credential of the role of the logs, which only a superuser may read: the
    /// credential of a role is not a secret of the database but a fact about the cluster.
    /// </summary>
    private static async Task<string?> ReadTheCredentialOfTheLogsRoleAsync()
    {
        await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT rolpassword FROM pg_catalog.pg_authid WHERE rolname = @role;
            """;
        command.Parameters.AddWithValue("role", LogsRole);

        try
        {
            return await command.ExecuteScalarAsync() as string;
        }
        catch (PostgresException refusal) when (refusal.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            throw new InvalidOperationException(
                "The credential of the role of the logs cannot be read: the connection of " +
                "the suite is not a superuser. The role of the logs is a role of the " +
                "cluster, and the owner of the database is the role that created it.",
                refusal);
        }
    }

    /// <summary>
    /// Brings the table of the logs up when it is not there: a test that ran before this
    /// one may have dropped it, and the migrations do not bring it back (they ran already).
    /// </summary>
    private static async Task EnsureTheTableIsThere()
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            CREATE SCHEMA IF NOT EXISTS "{DiagnosticLogTable.Schema}";

            {DiagnosticLogTable.CreateTableSql}
            """;
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Removes the line the test wrote: the role of the logs may not remove a log, so the
    /// platform removes it, and the table does not grow for every run of the test.
    /// </summary>
    private static async Task RemoveTheLineAsync(string line)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText =
            $"DELETE FROM {DiagnosticLogTable.QualifiedName} WHERE \"message\" = @line;";
        command.Parameters.AddWithValue("line", line);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Grants the roles of the deployment their rights, so the test does not depend on a
    /// run of the migrator having granted them before.
    /// </summary>
    private static async Task GrantTheRolesAsync()
    {
        var grantor = new DatabaseRoleGrantor(
            PostgresDatabase.ConnectionString,
            new DatabaseRoleGrants(
                "workflow_manager_runtime",
                LogsRole,
                "workflow_manager_migrator",
                "workflow_manager_audit_maintainer"),
            NullLogger<DatabaseRoleGrantor>.Instance);

        await grantor.ApplyAsync(CancellationToken.None);
    }
}
