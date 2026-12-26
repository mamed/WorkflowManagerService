namespace WorkflowManager.Core.Security;

/// <summary>
/// The settings of a tenant, written by the administration.
/// </summary>
/// <remarks>
/// The settings belong to a tenant: the retention of the audit of one tenant is not the
/// retention of the audit of another one. They are read and written by the administration
/// of the tenant, and the record of the write says who wrote them and when.
/// </remarks>
public sealed class SystemSettings
{
    private SystemSettings()
    {
    }

    /// <summary>The years the audit trail of the tenant is kept.</summary>
    public const int DefaultRetentionAuditYears = 5;

    /// <summary>The days an export of the tenant is kept.</summary>
    public const int DefaultRetentionExportsDays = 30;

    /// <summary>The days an object the antivirus refused is kept in the quarantine.</summary>
    public const int DefaultRetentionQuarantineDays = 30;

    /// <summary>The zone the timestamps of the tenant are shown in.</summary>
    public const string DefaultZone = "UTC";

    public string TenantId { get; private set; } = string.Empty;

    public int RetentionAuditYears { get; private set; }

    public int RetentionExportsDays { get; private set; }

    public int RetentionQuarantineDays { get; private set; }

    public string DefaultTimeZone { get; private set; } = DefaultZone;

    /// <summary>The officer who wrote the settings the last time.</summary>
    public string UpdatedBy { get; private set; } = string.Empty;

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// The version of the record. It grows with every write of the settings, and it is
    /// the token a caller sends back in <c>If-Match</c>: a write that carries a version
    /// that is not the one of the row changes no row.
    /// </summary>
    public int Version { get; private set; } = RecordVersion.Initial;

    /// <summary>
    /// The settings of a tenant that has never changed them.
    /// </summary>
    public static SystemSettings CreateDefault(string tenantId, DateTimeOffset updatedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);

        return new SystemSettings
        {
            TenantId = tenantId.Trim(),
            RetentionAuditYears = DefaultRetentionAuditYears,
            RetentionExportsDays = DefaultRetentionExportsDays,
            RetentionQuarantineDays = DefaultRetentionQuarantineDays,
            DefaultTimeZone = DefaultZone,
            UpdatedBy = string.Empty,
            UpdatedAtUtc = updatedAtUtc,
            Version = RecordVersion.Initial,
        };
    }

    /// <summary>
    /// The settings of a tenant, changed from the version the caller wrote against.
    /// </summary>
    /// <param name="expectedVersion">
    /// The version the caller read and wrote against: the record takes the next one,
    /// and the aggregate carries it — the answer of the write and the row of the store
    /// report the version of the record, and neither makes one up.
    /// </param>
    public static SystemSettings Create(
        string tenantId,
        int retentionAuditYears,
        int retentionExportsDays,
        int retentionQuarantineDays,
        string defaultTimeZone,
        string updatedBy,
        DateTimeOffset updatedAtUtc,
        int expectedVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultTimeZone);

        if (retentionAuditYears < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(retentionAuditYears));
        }

        if (retentionExportsDays < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(retentionExportsDays));
        }

        if (retentionQuarantineDays < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(retentionQuarantineDays));
        }

        return new SystemSettings
        {
            TenantId = tenantId.Trim(),
            RetentionAuditYears = retentionAuditYears,
            RetentionExportsDays = retentionExportsDays,
            RetentionQuarantineDays = retentionQuarantineDays,
            DefaultTimeZone = defaultTimeZone.Trim(),
            UpdatedBy = updatedBy?.Trim() ?? string.Empty,
            UpdatedAtUtc = updatedAtUtc,
            Version = RecordVersion.Next(expectedVersion),
        };
    }

    /// <summary>
    /// Rebuilds the settings from persisted state.
    /// </summary>
    public static SystemSettings Restore(
        string tenantId,
        int retentionAuditYears,
        int retentionExportsDays,
        int retentionQuarantineDays,
        string defaultTimeZone,
        string updatedBy,
        DateTimeOffset updatedAtUtc,
        int version) =>
        new()
        {
            TenantId = tenantId,
            RetentionAuditYears = retentionAuditYears,
            RetentionExportsDays = retentionExportsDays,
            RetentionQuarantineDays = retentionQuarantineDays,
            DefaultTimeZone = defaultTimeZone,
            UpdatedBy = updatedBy,
            UpdatedAtUtc = updatedAtUtc,
            Version = version,
        };
}
