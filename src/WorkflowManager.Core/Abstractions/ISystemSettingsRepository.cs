using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Stores the settings of a tenant.
/// </summary>
public interface ISystemSettingsRepository
{
    /// <summary>
    /// The settings of the tenant, or null when the tenant never wrote any. A tenant
    /// without settings has the defaults, and the defaults are not a row.
    /// </summary>
    Task<SystemSettings?> GetAsync(string tenantId, CancellationToken cancellationToken);

    Task SaveAsync(SystemSettings settings, CancellationToken cancellationToken);
}
