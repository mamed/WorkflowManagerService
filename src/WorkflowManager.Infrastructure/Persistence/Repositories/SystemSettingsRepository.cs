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

    public async Task SaveAsync(SystemSettings settings, CancellationToken cancellationToken)
    {
        // The tracked row comes first: settings that were written in this unit of work
        // are not in the database yet, so the query alone would add them a second time.
        var entity = context.SystemSettings.Local.FirstOrDefault(stored =>
                stored.TenantId == settings.TenantId)
            ?? await context.SystemSettings
                .FirstOrDefaultAsync(stored => stored.TenantId == settings.TenantId, cancellationToken);

        if (entity is null)
        {
            context.SystemSettings.Add(settings.ToEntity());
        }
        else
        {
            context.Entry(entity).CurrentValues.SetValues(settings.ToEntity());
        }
    }
}
