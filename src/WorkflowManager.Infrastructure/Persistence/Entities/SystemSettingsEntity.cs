namespace WorkflowManager.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence shape of the settings of a tenant.
/// </summary>
public sealed class SystemSettingsEntity
{
    public string TenantId { get; set; } = string.Empty;

    public int RetentionAuditYears { get; set; }

    public int RetentionExportsDays { get; set; }

    public int RetentionQuarantineDays { get; set; }

    public string DefaultTimeZone { get; set; } = string.Empty;

    public string UpdatedBy { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAtUtc { get; set; }
}
