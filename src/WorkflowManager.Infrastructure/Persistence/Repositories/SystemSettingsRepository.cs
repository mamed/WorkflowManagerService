using Microsoft.EntityFrameworkCore;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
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
                    .SetProperty(stored => stored.Version, stored => stored.Version + 1),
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

        // The tenant never wrote its settings: the row is created with the version that
        // follows the version of the defaults.
        var entity = settings.ToEntity();
        entity.Version = expectedVersion + 1;

        context.SystemSettings.Add(entity);

        return true;
    }
}
