using Npgsql;
using WorkflowManager.Infrastructure.Persistence;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The migrations of the platform run behind a lock: several replicas of the platform may
/// start at the same time, and two of them must not run the same DDL at the same time.
/// </summary>
public class DatabaseMigratorTests : IAsyncLifetime
{
    public Task InitializeAsync()
    {
        TestDatabase.EnsureReady();

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task The_migrations_of_a_replica_wait_for_the_lock_of_the_other_one()
    {
        using var host = new IntegrationTestHost();
        var migrator = host.Get<DatabaseMigrator>();

        // The lock is held by another replica.
        await using var otherReplica = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await otherReplica.OpenAsync();

        await ExecuteAsync(otherReplica, "select pg_advisory_lock(@key);", DatabaseMigrator.MigrationLockKey);

        var migration = migrator.MigrateAllAsync(CancellationToken.None);

        // The replica waits for the lock instead of running its DDL at the same time.
        Assert.True(
            await WaitForAWaitingLockAsync(),
            "The replica did not wait for the lock of the other one.");

        await ExecuteAsync(otherReplica, "select pg_advisory_unlock(@key);", DatabaseMigrator.MigrationLockKey);

        // The lock is free, so the migrations run and finish.
        await migration.WaitAsync(TimeSpan.FromMinutes(2));
    }

    [PostgresFact]
    public async Task The_migrations_of_a_replica_run_when_the_lock_is_free()
    {
        using var host = new IntegrationTestHost();
        var migrator = host.Get<DatabaseMigrator>();

        await migrator.MigrateAllAsync(CancellationToken.None);

        // The schema of the platform and the one of the engine are there.
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            select count(*) from information_schema.tables
            where table_schema = 'workflow_mgr' and table_name = 'workflow_definitions';
            """;

        var tables = (long)(await command.ExecuteScalarAsync())!;

        Assert.Equal(1, tables);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, long key)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("key", key);

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Waits until the server reports a session that waits for an advisory lock: the
    /// replica of the test is waiting for the lock of the other one.
    /// </summary>
    private static async Task<bool> WaitForAWaitingLockAsync()
    {
        await using var connection = new NpgsqlConnection(PostgresDatabase.ConnectionString);
        await connection.OpenAsync();

        for (var attempt = 0; attempt < 100; attempt++)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                select count(*) from pg_locks where locktype = 'advisory' and not granted;
                """;

            var waiting = (long)(await command.ExecuteScalarAsync())!;

            if (waiting > 0)
            {
                return true;
            }

            await Task.Delay(100);
        }

        return false;
    }
}
