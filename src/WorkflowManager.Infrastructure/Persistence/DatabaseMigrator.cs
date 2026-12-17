using Elsa.EntityFrameworkCore.Modules.Management;
using Elsa.EntityFrameworkCore.Modules.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// Applies the pending migrations. A containerised stack starts with an empty database, so
/// the schema has to be brought up to date before the first request arrives.
/// </summary>
public sealed class DatabaseMigrator(
    IDbContextFactory<WorkflowManagerDbContext> contextFactory,
    IServiceProvider serviceProvider,
    ILogger<DatabaseMigrator> logger)
{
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
    public async Task MigrateEngineAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceProvider.CreateAsyncScope();

        await ApplyAsync<RuntimeElsaDbContext>(scope.ServiceProvider, cancellationToken);
        await ApplyAsync<ManagementElsaDbContext>(scope.ServiceProvider, cancellationToken);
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
