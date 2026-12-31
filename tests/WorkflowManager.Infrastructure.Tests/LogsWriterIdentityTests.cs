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
/// the identity operationally: the role connects as itself, writes a line of the trail and
/// reads it back, and it cannot change a line that was written. A trail that the writer
/// can change is not a trail, so the refusal of the change is part of the identity.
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

    /// <summary>
    /// The password the test gives the role, so the test does not depend on the password a
    /// deployment chose: the role of the tests is the role of the tests.
    /// </summary>
    private const string TestLogsPassword = "writer-identity-test-password";

    [PostgresFact]
    public async Task The_logs_role_writes_the_logs_and_reads_them()
    {
        TestDatabase.EnsureReady();
        await EnsureTheTableIsThere();
        await GrantTheRolesAsync();
        await SetTheLogsPasswordAsync();

        // The marker of the line: the table of the logs is not emptied between the tests,
        // so a line of an earlier run would otherwise be counted as this one. The marker
        // makes the count a count of the line this test wrote and of no other.
        var line = $"the line of the writer identity of the logs {Guid.NewGuid()}";

        try
        {
            await using var connection = OpenAsTheLogsRole();
            await connection.OpenAsync();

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

    [PostgresFact]
    public async Task The_logs_role_does_not_change_a_log_that_was_written()
    {
        TestDatabase.EnsureReady();
        await EnsureTheTableIsThere();
        await GrantTheRolesAsync();
        await SetTheLogsPasswordAsync();

        await using var connection = OpenAsTheLogsRole();
        await connection.OpenAsync();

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

    /// <summary>A connection that opens as the role the logs are written with.</summary>
    private static NpgsqlConnection OpenAsTheLogsRole()
    {
        var builder = new NpgsqlConnectionStringBuilder(TestDatabase.ConnectionString)
        {
            Username = LogsRole,
            Password = TestLogsPassword,
        };

        return new NpgsqlConnection(builder.ConnectionString);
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

    /// <summary>
    /// Gives the role of the logs the password the test connects with: the test database is
    /// the test database, and its roles carry the passwords of the tests.
    /// </summary>
    private static async Task SetTheLogsPasswordAsync()
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"ALTER ROLE {LogsRole} PASSWORD '{TestLogsPassword}';";
        await command.ExecuteNonQueryAsync();
    }
}
