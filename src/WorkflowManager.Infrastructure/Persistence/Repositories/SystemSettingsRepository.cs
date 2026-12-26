using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Entities;
using WorkflowManager.Infrastructure.Persistence.Mappings;

namespace WorkflowManager.Infrastructure.Persistence.Repositories;

/// <summary>
/// Stores the settings of a tenant.
/// </summary>
public sealed class SystemSettingsRepository(WorkflowManagerDbContext context) : ISystemSettingsRepository
{
    public async Task<SystemSettings?> GetAsync(string tenantId, CancellationToken cancellationToken)
    {
        var entity = await context.SystemSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(settings => settings.TenantId == tenantId, cancellationToken);

        return entity?.ToDomain();
    }

    public async Task<bool> TrySaveAsync(
        SystemSettings settings,
        int expectedVersion,
        CancellationToken cancellationToken)
    {
        // The version of the row is in the statement itself: a write that lost the race
        // against another one changes no row, and the caller is told that the settings
        // moved on under its hand.
        var updated = await context.SystemSettings
            .Where(stored =>
                stored.TenantId == settings.TenantId
                && stored.Version == expectedVersion)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(stored => stored.RetentionAuditYears, settings.RetentionAuditYears)
                    .SetProperty(stored => stored.RetentionExportsDays, settings.RetentionExportsDays)
                    .SetProperty(stored => stored.RetentionQuarantineDays, settings.RetentionQuarantineDays)
                    .SetProperty(stored => stored.DefaultTimeZone, settings.DefaultTimeZone)
                    .SetProperty(stored => stored.UpdatedBy, settings.UpdatedBy)
                    .SetProperty(stored => stored.UpdatedAtUtc, settings.UpdatedAtUtc)
                    .SetProperty(stored => stored.Version, settings.Version),
                cancellationToken);

        if (updated == 1)
        {
            return true;
        }

        // The row is there, and it is not at the version the caller sent: the caller has
        // to read it again before it writes it.
        var exists = await context.SystemSettings
            .AnyAsync(stored => stored.TenantId == settings.TenantId, cancellationToken);

        if (exists)
        {
            return false;
        }

        // The tenant never wrote its settings, and the caller sent a version that is not
        // the initial one: the compare-and-set is only meaningful once a row exists, and
        // a version that names no row is a precondition that was not met.
        if (expectedVersion != RecordVersion.Initial)
        {
            return false;
        }

        // The tenant never wrote its settings: the row is created with the version the
        // settings carry, which is the version that follows the defaults.
        //
        // The insert is **one statement**, and it writes the row only when the row is
        // not there: two writes of the same tenant at the same time cannot both create
        // it, and the one that comes second writes no row and is told that the
        // precondition of the caller was not met.
        //
        // The name of the table is read from the model of the context: the
        // configuration of the table is the one place that names it, and a second place
        // that named it would be a second place that drifts.
        var entityType = context.Model.FindEntityType(typeof(SystemSettingsEntity))
            ?? throw new InvalidOperationException("The table of the settings is not in the model of the context.");

        var table = entityType.GetTableName()
            ?? throw new InvalidOperationException("The table of the settings is not in the model of the context.");

        var schema = entityType.GetSchema();

        // The statement is built here and not at the call: the name of the table and the
        // name of the schema are names of the model, and the values of the row are
        // parameters of the statement.
        var statement =
            $"INSERT INTO \"{schema}\".\"{table}\"" +
            " (\"TenantId\", \"RetentionAuditYears\", \"RetentionExportsDays\", \"RetentionQuarantineDays\"," +
            " \"DefaultTimeZone\", \"UpdatedBy\", \"UpdatedAtUtc\", \"Version\")" +
            " VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7})" +
            " ON CONFLICT (\"TenantId\") DO NOTHING";

        var inserted = await context.Database.ExecuteSqlRawAsync(
            statement,
            [
                settings.TenantId,
                settings.RetentionAuditYears,
                settings.RetentionExportsDays,
                settings.RetentionQuarantineDays,
                settings.DefaultTimeZone,
                settings.UpdatedBy,
                settings.UpdatedAtUtc,
                settings.Version,
            ],
            cancellationToken);

        return inserted == 1;
    }
}
