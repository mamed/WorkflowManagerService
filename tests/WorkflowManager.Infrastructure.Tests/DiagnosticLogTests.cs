using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Serilog;
using WorkflowManager.Infrastructure.Observability;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The table of the diagnostic logs belongs to the platform: the sink only writes into it,
/// so a role that may write to the table and to nothing else can write to it - and the
/// table does not grow for ever.
/// </summary>
public class DiagnosticLogTests : IAsyncLifetime
{
    private const string WriterRole = "wms_log_writer";

    private const string WriterPassword = "log-writer-only";

    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_platform_brings_the_table_of_the_logs_up()
    {
        await DropTableAsync();
        await DropWriterRoleAsync();

        var provisioner = new DiagnosticLogTableProvisioner(
            new DiagnosticLogConnection(PostgresDatabase.ConnectionString),
            NullLogger<DiagnosticLogTableProvisioner>.Instance);

        await provisioner.EnsureTableAsync(CancellationToken.None);

        var columns = await ColumnsOfTheTableAsync();

        // The columns are the ones the sink writes: a table of another shape would take
        // every log of the platform.
        Assert.Equal(
            ["exception", "level", "log_event", "message", "message_template", "timestamp"],
            columns);
    }

    [PostgresFact]
    public async Task A_table_that_is_there_is_left_alone()
    {
        await DropTableAsync();

        await ExecuteAsync("""
            CREATE TABLE "workflow_mgr"."logs" (
                "message" text NULL,
                "message_template" text NULL,
                "level" integer NULL,
                "timestamp" timestamp without time zone NULL,
                "exception" text NULL,
                "log_event" jsonb NULL,
                "a_column_of_the_deployment" text NULL
            );
            """);

        var provisioner = new DiagnosticLogTableProvisioner(
            new DiagnosticLogConnection(PostgresDatabase.ConnectionString),
            NullLogger<DiagnosticLogTableProvisioner>.Instance);

        await provisioner.EnsureTableAsync(CancellationToken.None);

        // The platform does not change the shape of a table of a deployment that keeps its
        // own: the table is there, and it is the one the deployment wrote.
        Assert.Contains("a_column_of_the_deployment", await ColumnsOfTheTableAsync());
    }

    [PostgresFact]
    public async Task A_role_that_may_only_write_to_the_logs_can_write_to_them()
    {
        await DropTableAsync();
        await DropWriterRoleAsync();

        var provisioner = new DiagnosticLogTableProvisioner(
            new DiagnosticLogConnection(PostgresDatabase.ConnectionString),
            NullLogger<DiagnosticLogTableProvisioner>.Instance);

        await provisioner.EnsureTableAsync(CancellationToken.None);

        // The role of a least-privilege deployment: it may write into the table of the
        // logs, and it may not create the schema, the table or anything else.
        await ExecuteAsync($$"""
            CREATE ROLE "{{WriterRole}}" LOGIN PASSWORD '{{WriterPassword}}';
            GRANT USAGE ON SCHEMA "workflow_mgr" TO "{{WriterRole}}";
            GRANT INSERT ON "workflow_mgr"."logs" TO "{{WriterRole}}";
            """);

        var messages = new List<string>();

        Serilog.Debugging.SelfLog.Enable(message => messages.Add(message));

        try
        {
            using (var logger = new LoggerConfiguration()
                .WriteTo.PostgreSQL(
                    ConnectionStringOf(WriterRole),
                    DiagnosticLogTable.Name,
                    schemaName: DiagnosticLogTable.Schema,
                    needAutoCreateTable: false)
                .CreateLogger())
            {
                logger.Information("the platform worked");
            }

            Log.CloseAndFlush();

            // The log is written: the sink no longer needs a privilege it may not have.
            Assert.Equal(1, await CountOfTheLogsAsync());
            Assert.DoesNotContain(messages, message => message.Contains("42501", StringComparison.Ordinal));
        }
        finally
        {
            Serilog.Debugging.SelfLog.Disable();
            await DropWriterRoleAsync();
        }
    }

    [PostgresFact]
    public async Task The_logs_that_are_too_old_to_keep_are_removed()
    {
        await DropTableAsync();

        var provisioner = new DiagnosticLogTableProvisioner(
            new DiagnosticLogConnection(PostgresDatabase.ConnectionString),
            NullLogger<DiagnosticLogTableProvisioner>.Instance);

        await provisioner.EnsureTableAsync(CancellationToken.None);

        await ExecuteAsync("""
            INSERT INTO "workflow_mgr"."logs" ("message", "timestamp") VALUES
                ('an old log', now() - interval '30 days'),
                ('a log of last week', now() - interval '7 days'),
                ('a log of this minute', now());
            """);

        var store = new PostgresDiagnosticLogStore(new DiagnosticLogConnection(PostgresDatabase.ConnectionString));

        var removed = await store.RemoveOlderThanAsync(
            DateTime.UtcNow.AddDays(-14),
            CancellationToken.None);

        Assert.Equal(1, removed);
        Assert.Equal(2, await CountOfTheLogsAsync());
    }

    [PostgresFact]
    public async Task A_backlog_that_is_larger_than_one_batch_is_removed_in_batches()
    {
        await DropTableAsync();

        var provisioner = new DiagnosticLogTableProvisioner(
            new DiagnosticLogConnection(PostgresDatabase.ConnectionString),
            NullLogger<DiagnosticLogTableProvisioner>.Instance);

        await provisioner.EnsureTableAsync(CancellationToken.None);

        // More rows than one batch holds, so the removal has to make more than one round.
        var expired = PostgresDiagnosticLogStore.DefaultBatchSize + 1;

        await ExecuteAsync($$"""
            INSERT INTO "workflow_mgr"."logs" ("message", "timestamp")
            SELECT 'an old log ' || series, now() - interval '30 days'
            FROM generate_series(1, {{expired}}) AS series;

            INSERT INTO "workflow_mgr"."logs" ("message", "timestamp") VALUES
                ('a log of last week', now() - interval '7 days');
            """);

        var store = new PostgresDiagnosticLogStore(new DiagnosticLogConnection(PostgresDatabase.ConnectionString));

        var removed = await store.RemoveOlderThanAsync(
            DateTime.UtcNow.AddDays(-14),
            CancellationToken.None);

        // Every expired row is gone, and the count the store returns is the count of the
        // expired rows - and the removal had to make more than one round for it.
        Assert.Equal(expired, removed);
        Assert.Equal(1, await CountOfTheLogsAsync());
    }

    [PostgresFact]
    public async Task The_removal_stops_when_it_is_cancelled()
    {
        await DropTableAsync();

        var provisioner = new DiagnosticLogTableProvisioner(
            new DiagnosticLogConnection(PostgresDatabase.ConnectionString),
            NullLogger<DiagnosticLogTableProvisioner>.Instance);

        await provisioner.EnsureTableAsync(CancellationToken.None);

        await ExecuteAsync("""
            INSERT INTO "workflow_mgr"."logs" ("message", "timestamp") VALUES
                ('an old log', now() - interval '30 days');
            """);

        var store = new PostgresDiagnosticLogStore(new DiagnosticLogConnection(PostgresDatabase.ConnectionString));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.RemoveOlderThanAsync(DateTime.UtcNow.AddDays(-14), cancelled.Token));

        // The token is read before the store opens its connection: the removal never
        // touched the table, so every row is still there.
        Assert.Equal(1, await CountOfTheLogsAsync());
    }

    private static string ConnectionStringOf(string role)
    {
        var builder = new NpgsqlConnectionStringBuilder(PostgresDatabase.ConnectionString)
        {
            Username = role,
            Password = WriterPassword,
        };

        return builder.ConnectionString;
    }

    private static async Task DropTableAsync() =>
        await ExecuteAsync("""DROP TABLE IF EXISTS "workflow_mgr"."logs";""");

    private static async Task DropWriterRoleAsync() =>
        await ExecuteAsync($"""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{WriterRole}') THEN
                    REVOKE ALL PRIVILEGES ON ALL TABLES IN SCHEMA "workflow_mgr" FROM "{WriterRole}";
                    DROP OWNED BY "{WriterRole}";
                    DROP ROLE "{WriterRole}";
                END IF;
            END
            $$;
            """);

    private static async Task<IReadOnlyList<string>> ColumnsOfTheTableAsync()
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT column_name FROM information_schema.columns
            WHERE table_schema = 'workflow_mgr' AND table_name = 'logs'
            ORDER BY column_name;
            """;

        var columns = new List<string>();

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    private static async Task<int> CountOfTheLogsAsync()
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();

        command.CommandText = """SELECT count(*) FROM "workflow_mgr"."logs";""";

        return Convert.ToInt32(await command.ExecuteScalarAsync() ?? 0);
    }

    private static async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await command.ExecuteNonQueryAsync();
    }
}
