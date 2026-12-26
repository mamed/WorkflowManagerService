using WorkflowManager.Core.Security;
using WorkflowManager.Infrastructure.Persistence.Entities;

namespace WorkflowManager.Infrastructure.Persistence.Mappings;

public static class SystemSettingsMappings
{
    public static SystemSettingsEntity ToEntity(this SystemSettings settings) =>
        new()
        {
            TenantId = settings.TenantId,
            RetentionAuditYears = settings.RetentionAuditYears,
            RetentionExportsDays = settings.RetentionExportsDays,
            RetentionQuarantineDays = settings.RetentionQuarantineDays,
            DefaultTimeZone = settings.DefaultTimeZone,
            UpdatedBy = settings.UpdatedBy,
            UpdatedAtUtc = settings.UpdatedAtUtc,
            Version = settings.Version,
        };

    public static SystemSettings ToDomain(this SystemSettingsEntity entity) =>
        SystemSettings.Restore(
            entity.TenantId,
            entity.RetentionAuditYears,
            entity.RetentionExportsDays,
            entity.RetentionQuarantineDays,
            entity.DefaultTimeZone,
            entity.UpdatedBy,
            entity.UpdatedAtUtc,
            entity.Version);
}
