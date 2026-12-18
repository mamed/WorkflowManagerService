using Elsa.EntityFrameworkCore.Modules.Management;
using Elsa.EntityFrameworkCore.Modules.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// Applies the pending migrations. A containerised stack starts with an empty database, so
/// the schema has to be brought up to date before the first request arrives.
/// </summary>
/// <remarks>
/// Several replicas of the platform may start at the same time, and two of them would
/// run the same DDL at the same time. The migrations therefore run behind a PostgreSQL
/// advisory lock: the first replica takes it and the others wait for it.
/// </remarks>
public sealed class DatabaseMigrator(
    IDbContextFactory<WorkflowManagerDbContext> contextFactory,
    IServiceProvider serviceProvider,
    ILogger<DatabaseMigrator> logger)
{
    /// <summary>
    /// The key of the lock that guards the migrations. Every replica of the platform waits
    /// for it, so two of them do not run the same DDL at the same time.
    /// </summary>
    /// <remarks>
    /// The key is a number of its own: it is not the hash of a name, so it cannot collide
    /// with the lock of another part of the platform by accident.
    /// </remarks>
    public const long MigrationLockKey = 7_318_224_651_009_933;

    /// <summary>
    /// Applies the pending migrations of the platform and of the engine, one replica at a
    /// time.
    /// </summary>
    public async Task MigrateAllAsync(CancellationToken cancellationToken)
    {
        await using var connection = await TakeLockAsync(cancellationToken);

        try
        {
            await MigrateAsync(cancellationToken);
            await MigrateEngineAsync(cancellationToken);
        }
        finally
        {
            await ReleaseLockAsync(connection, cancellationToken);
        }
    }

    /// <summary>
    /// Applies the pending migrations of the platform.
    /// </summary>
    /// <remarks>
    /// The caller holds the lock of the migrations: the DDL of two replicas must not run
    /// at the same time.
    /// </remarks>
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).ToArray();

        if (pending.Length == 0)
        {
            logger.LogInformation("The database is up to date.");
            return;
        }

        logger.LogInformation("Applying {Count} migration(s): {Migrations}.", pending.Length, string.Join(", ", pending));

        await context.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>
    /// Brings up the tables of the engine. The engine keeps its own schema, and each of its
    /// modules has its own context, so they are applied one by one.
    /// </summary>
    /// <remarks>
    /// The caller holds the lock of the migrations: the DDL of two replicas must not run
    /// at the same time.
    /// </remarks>
    public async Task MigrateEngineAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceProvider.CreateAsyncScope();

        await ApplyAsync<RuntimeElsaDbContext>(scope.ServiceProvider, cancellationToken);
        await ApplyAsync<ManagementElsaDbContext>(scope.ServiceProvider, cancellationToken);
    }

    /// <summary>
    /// Opens a connection of its own and takes the lock of the migrations on it.
    /// </summary>
    /// <remarks>
    /// The lock belongs to the session, so it is held by this connection alone. The
    /// connection waits for the lock of the other replica without a timeout of its own: the
    /// caller decides how long it waits.
    /// </remarks>
    private async Task<NpgsqlConnection> TakeLockAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var connectionString = context.Database.GetConnectionString()
            ?? throw new InvalidOperationException("The connection of the platform is not configured.");

        var connection = new NpgsqlConnection(connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = "select pg_advisory_lock(@key);";
        command.Parameters.AddWithValue("key", MigrationLockKey);

        await command.ExecuteNonQueryAsync(cancellationToken);

        logger.LogInformation("The lock of the migrations is taken.");

        return connection;
    }

    /// <summary>
    /// Gives the lock of the migrations back.
    /// </summary>
    /// <remarks>
    /// The lock belongs to the session, so closing the connection releases it in any
    /// case. A failure to release it explicitly is therefore reported and not fatal.
    /// </remarks>
    private async Task ReleaseLockAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "select pg_advisory_unlock(@key);";
            command.Parameters.AddWithValue("key", MigrationLockKey);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogWarning(failure, "The lock of the migrations could not be released explicitly.");
        }
    }

    private async Task ApplyAsync<TContext>(IServiceProvider provider, CancellationToken cancellationToken)
        where TContext : DbContext
    {
        var context = provider.GetService<TContext>();

        if (context is null)
        {
            // The module is not enabled, so it has no tables.
            return;
        }

        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).ToArray();

        if (pending.Length == 0)
        {
            return;
        }

        logger.LogInformation(
            "Applying {Count} engine migration(s) for {Context}: {Migrations}.",
            pending.Length,
            typeof(TContext).Name,
            string.Join(", ", pending));

        await context.Database.MigrateAsync(cancellationToken);
    }
}
