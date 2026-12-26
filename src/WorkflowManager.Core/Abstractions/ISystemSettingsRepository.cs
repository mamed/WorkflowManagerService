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

    /// <summary>
    /// Writes the settings of the tenant and grows its version — but only when the row
    /// is at the version the caller sent. It answers whether the row was written: a
    /// write of zero rows is a precondition that was not met and not a change.
    /// </summary>
    Task<bool> TrySaveAsync(
        SystemSettings settings,
        int expectedVersion,
        CancellationToken cancellationToken);
}
