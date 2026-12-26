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

    public Task SaveAsync(SystemSettings settings, CancellationToken cancellationToken)
    {
        Settings[settings.TenantId] = settings;

        return Task.CompletedTask;
    }
}
