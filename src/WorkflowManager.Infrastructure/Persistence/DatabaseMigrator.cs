using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace WorkflowManager.Infrastructure.Persistence;

/// <summary>
/// Applies the pending migrations. A containerised stack starts with an empty database, so
/// the schema has to be brought up to date before the first request arrives.
/// </summary>
public sealed class DatabaseMigrator(
    IDbContextFactory<WorkflowManagerDbContext> contextFactory,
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
}
