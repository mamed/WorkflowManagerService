using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The database of a deployment that is split in two: a role that may create and a role
/// that may not. The run of the migrator hands the rights over, and the runtime of the
/// platform finds them already there.
/// </summary>
public class DatabaseRoleGrantorTests : IAsyncLifetime
{
    private const string RuntimeRole = "wms_runtime";

    private const string LogsRole = "wms_logs";

    private const string RolePassword = "the-password-of-the-role";

    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();

        // The trail of the platform is emptied before each test, so a test does not
        // count the records of another one.
        PostgresDatabase.ResetPlatformTables();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_runtime_role_may_read_and_write_the_data_of_the_platform()
    {
        await DropRolesAsync();
        await CreateRoleAsync(RuntimeRole);

        try
        {
            await GrantAsync(new DatabaseRoleGrants(RuntimeRole, null));

            // The role writes the data of the platform: it is the role the service runs
            // with.
            await using (var connection = await OpenAsync(RuntimeRole))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    INSERT INTO "workflow_mgr"."groups" ("GroupId", "TenantId", "Name")
                    VALUES ('group-of-the-runtime', 'tenant-1', 'A group')
                    ON CONFLICT DO NOTHING;
                    """;

                await command.ExecuteNonQueryAsync();
            }

            // The role creates nothing: the schema is brought up by the run of the
            // migrator, and a role that may create is a role that may write into the
            // schema of the platform.
            await using (var connection = await OpenAsync(RuntimeRole))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """CREATE TABLE "workflow_mgr"."a_table_of_the_runtime" (id int);""";

                var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
            }
        }
        finally
        {
            await DropRolesAsync();
        }
    }

    [PostgresFact]
    public async Task The_role_of_the_sink_may_only_write_into_the_logs()
    {
        await DropRolesAsync();
        await CreateRoleAsync(LogsRole);

        // The logs of another test are in the table as well, and the test counts its own.
        await ExecuteAsync("""DELETE FROM "workflow_mgr"."logs" WHERE "message" = 'a log';""");

        try
        {
            await GrantAsync(new DatabaseRoleGrants(null, LogsRole));

            // The sink writes the logs.
            await using (var connection = await OpenAsync(LogsRole))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    INSERT INTO "workflow_mgr"."logs" ("message", "timestamp") VALUES ('a log', now());
                    """;

                await command.ExecuteNonQueryAsync();
            }

            // The sink reads the logs.
            await using (var connection = await OpenAsync(LogsRole))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT count(*) FROM "workflow_mgr"."logs" WHERE "message" = 'a log';
                    """;

                Assert.Equal(1, Convert.ToInt32(await command.ExecuteScalarAsync() ?? 0));
            }

            // The sink does not read the data of the platform: it writes the logs and
            // nothing else.
            await using (var connection = await OpenAsync(LogsRole))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """SELECT count(*) FROM "workflow_mgr"."groups";""";

                var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
            }

            // The sink does not remove a log either: that is the work of the platform.
            await using (var connection = await OpenAsync(LogsRole))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """DELETE FROM "workflow_mgr"."logs";""";

                var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
            }
        }
        finally
        {
            await DropRolesAsync();
        }
    }

    [PostgresFact]
    public async Task The_runtime_role_may_append_a_record_of_the_trail_and_read_it()
    {
        await DropRolesAsync();
        await CreateRoleAsync(RuntimeRole);

        try
        {
            await GrantAsync(new DatabaseRoleGrants(RuntimeRole, null));

            // The runtime writes the records of the trail: it is the role the service
            // runs with, and every request leaves a record.
            await using (var connection = await OpenAsync(RuntimeRole))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    INSERT INTO "workflow_mgr"."audit_events" (
                        "EventId", "TimestampUtc", "TenantId", "CorrelationId", "ActorUserId",
                        "Action", "ResourceType", "ResourceId", "Outcome", "Metadata")
                    VALUES (
                        '44444444-4444-4444-4444-444444444444', now(), 'tenant-1', 'corr-1', 'user-1',
                        'Workflow.Instance.Start', 'WorkflowInstance', 'instance-1', 'Succeeded', '{}');
                    """;

                await command.ExecuteNonQueryAsync();
            }

            // And it reads them back.
            await using (var connection = await OpenAsync(RuntimeRole))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT count(*) FROM "workflow_mgr"."audit_events"
                    WHERE "EventId" = '44444444-4444-4444-4444-444444444444';
                    """;

                Assert.Equal(1, Convert.ToInt32(await command.ExecuteScalarAsync() ?? 0));
            }
        }
        finally
        {
            await DropRolesAsync();
        }
    }

    [PostgresFact]
    public async Task The_runtime_role_may_not_change_a_record_of_the_trail()
    {
        await DropRolesAsync();
        await CreateRoleAsync(RuntimeRole);

        try
        {
            await GrantAsync(new DatabaseRoleGrants(RuntimeRole, null));

            // The trail is appended and never changed: the runtime may not change a
            // record, and it may not remove one either.
            foreach (var statement in new[]
            {
                """UPDATE "workflow_mgr"."audit_events" SET "Action" = 'Changed';""",
                """DELETE FROM "workflow_mgr"."audit_events";""",
                """TRUNCATE "workflow_mgr"."audit_events";""",
            })
            {
                await using var connection = await OpenAsync(RuntimeRole);
                await using var command = connection.CreateCommand();
                command.CommandText = statement;

                var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
            }
        }
        finally
        {
            await DropRolesAsync();
        }
    }

    [PostgresFact]
    public async Task The_runtime_role_may_not_change_a_record_through_its_partition()
    {
        await DropRolesAsync();
        await CreateRoleAsync(RuntimeRole);

        try
        {
            await GrantAsync(new DatabaseRoleGrants(RuntimeRole, null));

            // A partition of the trail is a table of its own, and it may not be a way
            // around the rule of the trail.
            var partitions = await NamesAsync("""
                SELECT c.relname
                FROM pg_class c
                JOIN pg_inherits i ON i.inhrelid = c.oid
                JOIN pg_class parent ON parent.oid = i.inhparent
                WHERE parent.relname = 'audit_events' AND c.relispartition
                ORDER BY c.relname;
                """);

            Assert.NotEmpty(partitions);

            foreach (var partition in partitions)
            {
                await using var connection = await OpenAsync(RuntimeRole);
                await using var command = connection.CreateCommand();
                command.CommandText = $"""DELETE FROM "workflow_mgr"."{partition}";""";

                var failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
            }
        }
        finally
        {
            await DropRolesAsync();
        }
    }

    [PostgresFact]
    public async Task A_deployment_that_names_no_role_grants_nothing()
    {
        var grantor = new DatabaseRoleGrantor(
            PostgresDatabase.ConnectionString,
            DatabaseRoleGrants.None,
            NullLogger<DatabaseRoleGrantor>.Instance);

        // The deployment that is not split has no role to grant anything to, and the run
        // that brings the schema up does not fail over it.
        await grantor.ApplyAsync(CancellationToken.None);
    }

    [Fact]
    public async Task A_name_that_is_not_the_name_of_a_role_is_refused()
    {
        var grantor = new DatabaseRoleGrantor(
            PostgresDatabase.ConnectionString,
            new DatabaseRoleGrants("the role of the runtime", null),
            NullLogger<DatabaseRoleGrantor>.Instance);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => grantor.ApplyAsync(CancellationToken.None));

        Assert.Contains("the role of the runtime", failure.Message, StringComparison.Ordinal);
    }

    private static async Task GrantAsync(DatabaseRoleGrants grants)
    {
        var grantor = new DatabaseRoleGrantor(
            PostgresDatabase.ConnectionString,
            grants,
            NullLogger<DatabaseRoleGrantor>.Instance);

        await grantor.ApplyAsync(CancellationToken.None);
    }

    private static async Task<NpgsqlConnection> OpenAsync(string role)
    {
        var builder = new NpgsqlConnectionStringBuilder(PostgresDatabase.ConnectionString)
        {
            Username = role,
            Password = RolePassword,
        };

        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();

        return connection;
    }

    private static async Task CreateRoleAsync(string role) =>
        await ExecuteAsync($"""CREATE ROLE "{role}" LOGIN PASSWORD '{RolePassword}';""");

    private static async Task DropRolesAsync()
    {
        // A connection that was opened with a role that is dropped stays in the pool,
        // and the next test that opens one with a role of the same name gets a
        // connection of a role that is not there any more.
        NpgsqlConnection.ClearAllPools();

        await ExecuteAsync($$"""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{{RuntimeRole}}') THEN
                    REVOKE ALL PRIVILEGES ON ALL TABLES IN SCHEMA "workflow_mgr" FROM "{{RuntimeRole}}";
                    DROP OWNED BY "{{RuntimeRole}}";
                    DROP ROLE "{{RuntimeRole}}";
                END IF;
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{{LogsRole}}') THEN
                    REVOKE ALL PRIVILEGES ON ALL TABLES IN SCHEMA "workflow_mgr" FROM "{{LogsRole}}";
                    DROP OWNED BY "{{LogsRole}}";
                    DROP ROLE "{{LogsRole}}";
                END IF;
            END
            $$;
            """);
    }

    private static async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<IReadOnlyList<string>> NamesAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await using var reader = await command.ExecuteReaderAsync();

        var names = new List<string>();

        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
