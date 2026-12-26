using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Tests;

/// <summary>
/// The settings of the tenants, kept in memory.
/// </summary>
public sealed class FakeSystemSettingsRepository : ISystemSettingsRepository
{
    public Dictionary<string, SystemSettings> Settings { get; } = [];

    public Task<SystemSettings?> GetAsync(string tenantId, CancellationToken cancellationToken) =>
        Task.FromResult(Settings.GetValueOrDefault(tenantId));

    public Task<bool> TrySaveAsync(
        SystemSettings settings,
        int expectedVersion,
        CancellationToken cancellationToken)
    {
        // The write carries the version in its own condition, like the row of the store
        // does: a write of a version that is not the one of the row changes nothing.
        var current = Settings.GetValueOrDefault(settings.TenantId);

        if (current is not null)
        {
            if (current.Version != expectedVersion)
            {
                return Task.FromResult(false);
            }
        }
        else if (expectedVersion != RecordVersion.Initial)
        {
            // A tenant that never wrote its settings has the defaults, and the defaults
            // are at the initial version: a write that names another version names no
            // row, so the precondition of the caller was not met.
            return Task.FromResult(false);
        }

        Settings[settings.TenantId] = SystemSettings.Restore(
            settings.TenantId,
            settings.RetentionAuditYears,
            settings.RetentionExportsDays,
            settings.RetentionQuarantineDays,
            settings.DefaultTimeZone,
            settings.UpdatedBy,
            settings.UpdatedAtUtc,
            settings.Version);

        return Task.FromResult(true);
    }
}
